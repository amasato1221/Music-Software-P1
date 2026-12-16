using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.IO;

/// <summary>MusicXML の読み込み結果（最初のパート1つ分）。</summary>
/// <param name="Track">読み込んだトラック（音符・音部記号・チューニング・弦の指定）</param>
/// <param name="Tempo">最初のテンポ（書いてなければ null）</param>
/// <param name="Time">最初の拍子（分子・分母。書いてない・使えない拍子なら null）</param>
/// <param name="Key">最初の調（主音 0～11 とスケール。書いてなければ null）</param>
/// <param name="Chords">コード名（コードトラックの形。なければ空）</param>
/// <param name="PartCount">ファイルにあったパートの数</param>
/// <param name="Notes">読み飛ばしたものなどの知らせ（画面に出す文。なければ空）</param>
public sealed record MusicXmlImportResult(
    SequencerTrack Track,
    double? Tempo,
    (int Numerator, int Denominator)? Time,
    (int Root, ScaleType Scale)? Key,
    IReadOnlyList<ChordRegion> Chords,
    int PartCount,
    IReadOnlyList<string> Notes);

/// <summary>
/// MusicXML（.musicxml・.xml、圧縮した .mxl）の最初のパートを、シーケンサーのトラック1つに読み込む。
/// 音符・和音・タイ・休符（位置だけ）・音部記号・拍子・調・テンポ・コード名・TAB の弦を読む。
/// 装飾音符は読み飛ばし、途中の拍子・調の変更は最初のものを使う（知らせに書く）。
/// </summary>
public static class MusicXmlImporter
{
    /// <summary>ファイルの種類（開くダイアログ用）</summary>
    public const string Filter = "MusicXML (*.musicxml;*.mxl;*.xml)|*.musicxml;*.mxl;*.xml";

    /// <summary>圧縮した MusicXML の中のファイルの大きさの上限（バイト）</summary>
    public const long MaxEntryBytes = 64L * 1024 * 1024;

    /// <summary>読み込んだトラックの名前（パート名がないとき）</summary>
    public const string DefaultTrackName = "MusicXML";

    private static readonly string[] Letters = { "C", "D", "E", "F", "G", "A", "B" };

    /// <summary>読み込む。読めない形式なら <see cref="InvalidDataException"/>。</summary>
    /// <param name="stream">読み込むファイル（閉じない。.mxl なら先頭が ZIP の印）</param>
    public static MusicXmlImportResult Import(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        buffer.Position = 0;
        XDocument doc = IsZip(buffer) ? LoadCompressed(buffer) : LoadXml(buffer);
        return Read(doc);
    }

    /// <summary>調号と長調・短調から、キーの主音（0～11）とスケールを求める。</summary>
    public static (int Root, ScaleType Scale) KeyFromFifths(int fifths, bool minor)
    {
        int major = Scales.Mod12(fifths * 7);
        return minor ? (Scales.Mod12(major + 9), Scales.NaturalMinor) : (major, Scales.Major);
    }

    /// <summary>先頭が ZIP の印（PK\x03\x04）か。</summary>
    internal static bool IsZip(Stream stream)
    {
        Span<byte> head = stackalloc byte[4];
        int read = stream.Read(head);
        stream.Position = 0;
        return read == 4 && head[0] == 0x50 && head[1] == 0x4B && head[2] == 0x03 && head[3] == 0x04;
    }

    /// <summary>圧縮した MusicXML（.mxl）から本体を読む（META-INF/container.xml の rootfile、なければ最初の .xml/.musicxml）。</summary>
    internal static XDocument LoadCompressed(Stream stream, long maxEntryBytes = MaxEntryBytes)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        string? rootPath = null;
        if (zip.GetEntry("META-INF/container.xml") is { } container)
        {
            XDocument c = LoadEntry(container, maxEntryBytes);
            rootPath = AttrText(c.Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile"), "full-path");
        }

        ZipArchiveEntry? entry = rootPath is null ? null : zip.GetEntry(rootPath);
        entry ??= zip.Entries.FirstOrDefault(e =>
            !e.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase)
            && (e.FullName.EndsWith(".musicxml", StringComparison.OrdinalIgnoreCase) || e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)));
        if (entry is null)
        {
            throw new InvalidDataException("圧縮した MusicXML の中に楽譜のファイルが見つかりません。");
        }

        return LoadEntry(entry, maxEntryBytes);
    }

    private static XDocument LoadEntry(ZipArchiveEntry entry, long maxEntryBytes)
    {
        if (entry.Length > maxEntryBytes)
        {
            throw new InvalidDataException("圧縮した MusicXML の中のファイルが大きすぎます。");
        }

        using Stream s = entry.Open();
        var copy = new MemoryStream();
        s.CopyTo(copy);
        copy.Position = 0;
        return LoadXml(copy);
    }

    /// <summary>XML を読む（DTD は読まない・外部のファイルを読みに行かない）。</summary>
    internal static XDocument LoadXml(Stream stream)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        try
        {
            using XmlReader reader = XmlReader.Create(stream, settings);
            return XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"MusicXML として読めません（{ex.Message}）。", ex);
        }
    }

    /// <summary>読み込んだ XML からトラックを作る。</summary>
    internal static MusicXmlImportResult Read(XDocument doc)
    {
        XElement root = doc.Root ?? throw new InvalidDataException("MusicXML として読めません（中身が空です）。");
        if (root.Name.LocalName == "score-timewise")
        {
            throw new InvalidDataException("小節ごとに並べた形式（score-timewise）の MusicXML には対応していません。パートごとの形式（score-partwise）で書き出してください。");
        }

        if (root.Name.LocalName != "score-partwise")
        {
            throw new InvalidDataException("MusicXML の楽譜ではありません。");
        }

        List<XElement> parts = root.Elements("part").ToList();
        if (parts.Count == 0)
        {
            throw new InvalidDataException("MusicXML にパートがありません。");
        }

        XElement part = parts[0];
        string? id = AttrText(part, "id");
        XElement? scorePart = root.Elements("part-list").Elements("score-part").FirstOrDefault(p => AttrText(p, "id") == id);
        string? partName = Text(scorePart, "part-name");
        var state = new PartReader();
        state.ReadPart(part);

        var notes = new List<string>();
        if (parts.Count > 1)
        {
            notes.Add($"{parts.Count} パートのうち、最初のパートだけを読み込みました。");
        }

        notes.AddRange(state.Notes);
        var track = new SequencerTrack
        {
            Name = string.IsNullOrEmpty(partName) ? DefaultTrackName : partName,
            Notes = state.BuildNotes(),
            Notation = state.BuildNotation(),
        };
        return new MusicXmlImportResult(track, state.Tempo, state.Time, state.Key, state.BuildChords(), parts.Count, notes);
    }

    /// <summary>子の要素の文字（前後の空白を除く）。親か子がなければ null。</summary>
    private static string? Text(XElement? parent, string name) => parent?.Element(name)?.Value.Trim();

    /// <summary>属性の値。要素か属性がなければ null。</summary>
    private static string? AttrText(XElement? element, string name) => element?.Attribute(name)?.Value;

    private static int? ParseInt(string? text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;

    private static double? ParseDouble(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;

    /// <summary>幹音・変化・オクターブからノート番号を求める（0～127 でなければ null）。</summary>
    internal static int? MidiOf(string? step, double alter, int? octave)
    {
        int index = Array.IndexOf(Letters, step?.ToUpperInvariant());
        if (index < 0 || octave is null)
        {
            return null;
        }

        int note = ((octave.Value + 1) * 12) + KeySignature.NaturalPitch(index) + (int)Math.Round(alter);
        return note is >= 0 and <= 127 ? note : null;
    }

    /// <summary>1パートを読み進める状態。</summary>
    private sealed class PartReader
    {
        private readonly List<RawNote> _raw = new();
        private readonly List<(long Tick, string Name)> _harmonies = new();
        private readonly Dictionary<int, StaffInfo> _staves = new();
        private readonly HashSet<string> _notes = new();
        private int _divisions = 1;
        private long _pieceEnd;

        public double? Tempo { get; private set; }

        public (int Numerator, int Denominator)? Time { get; private set; }

        public (int Root, ScaleType Scale)? Key { get; private set; }

        public IEnumerable<string> Notes => _notes;

        private bool HasTime { get; set; }

        private bool HasKey { get; set; }

        private long BarTicks => Time is { } t ? (long)SequencerProject.Ppq * 4 * t.Numerator / t.Denominator : SequencerProject.Ppq * 4L;

        public void ReadPart(XElement part)
        {
            long measureStart = 0;
            foreach (XElement measure in part.Elements("measure"))
            {
                long cursor = 0;
                long maxCursor = 0;
                long lastStart = 0;
                foreach (XElement e in measure.Elements())
                {
                    switch (e.Name.LocalName)
                    {
                        case "attributes":
                            ReadAttributes(e);
                            break;
                        case "direction":
                            foreach (XElement sound in e.Elements("sound"))
                            {
                                ReadSound(sound);
                            }

                            break;
                        case "sound":
                            ReadSound(e);
                            break;
                        case "harmony":
                            ReadHarmony(e, measureStart + cursor);
                            break;
                        case "backup":
                            cursor = Math.Max(0, cursor - Ticks(Text(e, "duration")));
                            break;
                        case "forward":
                            cursor += Ticks(Text(e, "duration"));
                            maxCursor = Math.Max(maxCursor, cursor);
                            break;
                        case "note":
                            if (e.Element("grace") is not null)
                            {
                                _notes.Add("装飾音符は読み込んでいません。");
                                break;
                            }

                            bool isChord = e.Element("chord") is not null;
                            long start = isChord ? lastStart : cursor;
                            long duration = Ticks(Text(e, "duration"));
                            ReadNote(e, measureStart + start, duration);
                            if (!isChord)
                            {
                                lastStart = cursor;
                                cursor += duration;
                            }

                            maxCursor = Math.Max(maxCursor, start + duration);
                            break;
                    }
                }

                measureStart += maxCursor > 0 ? maxCursor : BarTicks;
            }

            _pieceEnd = measureStart;
        }

        public List<NoteEvent> BuildNotes()
        {
            // TAB の譜表と五線の両方に同じ音があるときは五線の音を使い、TAB から弦だけもらう
            bool hasStandard = _raw.Any(n => !IsTabStaff(n.Staff));
            var source = _raw.Where(n => IsTabStaff(n.Staff) != hasStandard).OrderBy(n => n.Start).ThenBy(n => n.Note).ToList();
            var tabs = hasStandard ? _raw.Where(n => IsTabStaff(n.Staff) && n.String is not null).ToList() : new List<RawNote>();
            int strings = BuildTuning()?.Count ?? TabTunings.MaxStrings;

            var result = new List<NoteEvent>();
            var open = new Dictionary<int, NoteEvent>();
            foreach (RawNote raw in source)
            {
                int? tabString = raw.String ?? tabs.FirstOrDefault(t => t.Start == raw.Start && t.Note == raw.Note)?.String;
                if (tabString is int s && (s < 1 || s > strings))
                {
                    tabString = null;
                }

                NoteEvent note;
                if (raw.TieStop && open.TryGetValue(raw.Note, out NoteEvent? previous) && previous.EndTick == raw.Start)
                {
                    previous.LengthTicks += raw.Duration;
                    note = previous;
                }
                else
                {
                    if (raw.Duration <= 0)
                    {
                        continue;
                    }

                    note = new NoteEvent(raw.Start, raw.Duration, raw.Note, raw.Velocity) { TabString = tabString };
                    result.Add(note);
                }

                if (raw.TieStart)
                {
                    open[raw.Note] = note;
                }
                else
                {
                    open.Remove(raw.Note);
                }
            }

            return result;
        }

        public TrackNotation BuildNotation()
        {
            var notation = new TrackNotation { Clef = DecideClef() };
            if (BuildTuning() is { } tuning)
            {
                notation.TuningNotes = tuning.ToList();
                notation.TuningName = TabTunings.FindByNotes(tuning)?.Name ?? TabTunings.CustomName;
            }

            return notation;
        }

        public List<ChordRegion> BuildChords()
        {
            var sorted = _harmonies.GroupBy(h => h.Tick).Select(g => g.Last()).OrderBy(h => h.Tick).ToList();
            var result = new List<ChordRegion>();
            for (int i = 0; i < sorted.Count; i++)
            {
                long end = i + 1 < sorted.Count ? sorted[i + 1].Tick : Math.Max(_pieceEnd, sorted[i].Tick + BarTicks);
                result.Add(new ChordRegion(sorted[i].Tick, end - sorted[i].Tick, sorted[i].Name));
            }

            return result;
        }

        private bool IsTabStaff(int staff) => _staves.TryGetValue(staff, out StaffInfo? info) && info.Sign == "TAB";

        private ClefMode DecideClef()
        {
            var standard = _staves.Where(kv => kv.Value.Sign is "G" or "F").OrderBy(kv => kv.Key).Select(kv => kv.Value).ToList();
            if (standard.Count >= 2 && standard[0].Sign == "G" && standard[1].Sign == "F")
            {
                return ClefMode.Grand;
            }

            if (standard.Count == 1)
            {
                StaffInfo s = standard[0];
                return s.Sign == "F" ? ClefMode.Bass : s.OctaveChange == -1 ? ClefMode.Treble8vb : ClefMode.Treble;
            }

            return standard.Count == 0 && _staves.Values.Any(s => s.Sign == "TAB") ? ClefMode.Treble8vb : ClefMode.Auto;
        }

        /// <summary>TAB の開放弦（1弦から順）。書いてない・使えない本数なら null。</summary>
        private IReadOnlyList<int>? BuildTuning()
        {
            StaffInfo? info = _staves.Values.FirstOrDefault(s => s.Tuning.Count > 0);
            if (info is null)
            {
                return null;
            }

            int lines = info.Lines ?? info.Tuning.Keys.Max();
            var notes = new List<int>();
            for (int line = lines; line >= 1; line--)
            {
                if (!info.Tuning.TryGetValue(line, out int note))
                {
                    return null;
                }

                notes.Add(note);
            }

            return TabTunings.IsValid(notes) ? notes : null;
        }

        private long Ticks(string? divisions)
        {
            double value = ParseDouble(divisions) ?? 0;
            return Math.Max(0, (long)Math.Round(value * SequencerProject.Ppq / _divisions));
        }

        private StaffInfo Staff(int number)
        {
            if (!_staves.TryGetValue(number, out StaffInfo? info))
            {
                info = new StaffInfo();
                _staves[number] = info;
            }

            return info;
        }

        private void ReadAttributes(XElement e)
        {
            if (ParseInt(Text(e, "divisions")) is int d && d > 0)
            {
                _divisions = d;
            }

            if (e.Element("key") is { } key && ParseInt(Text(key, "fifths")) is int fifths)
            {
                var parsed = KeyFromFifths(Math.Clamp(fifths, -7, 7), Text(key, "mode") == "minor");
                if (!HasKey)
                {
                    HasKey = true;
                    Key = parsed;
                }
                else if (Key.GetValueOrDefault() != parsed)
                {
                    _notes.Add("途中の調の変更は読み込んでいません（最初の調を使います）。");
                }
            }

            if (e.Element("time") is { } time)
            {
                ReadTime(time);
            }

            foreach (XElement clef in e.Elements("clef"))
            {
                StaffInfo info = Staff(ParseInt(AttrText(clef, "number")) ?? 1);
                info.Sign ??= Text(clef, "sign")?.ToUpperInvariant();
                info.OctaveChange ??= ParseInt(Text(clef, "clef-octave-change")) ?? 0;
            }

            foreach (XElement details in e.Elements("staff-details"))
            {
                StaffInfo info = Staff(ParseInt(AttrText(details, "number")) ?? 1);
                info.Lines ??= ParseInt(Text(details, "staff-lines"));
                foreach (XElement t in details.Elements("staff-tuning"))
                {
                    int? line = ParseInt(AttrText(t, "line"));
                    int? note = MidiOf(Text(t, "tuning-step"), ParseDouble(Text(t, "tuning-alter")) ?? 0, ParseInt(Text(t, "tuning-octave")));
                    if (line is int l && note is int n)
                    {
                        info.Tuning[l] = n;
                    }
                }
            }
        }

        private void ReadTime(XElement time)
        {
            int? beats = ParseInt(Text(time, "beats"));
            int? type = ParseInt(Text(time, "beat-type"));
            (int, int)? parsed = beats is int b && b is >= 1 and <= 32 && type is int t && SequencerProject.IsValidDenominator(t) ? (b, t) : null;
            if (HasTime)
            {
                if (parsed != Time)
                {
                    _notes.Add("途中の拍子の変更は読み込んでいません（最初の拍子を使います）。");
                }

                return;
            }

            HasTime = true;
            Time = parsed;
            if (parsed is null)
            {
                _notes.Add("使えない拍子のため、拍子は読み込んでいません。");
            }
        }

        private void ReadSound(XElement sound)
        {
            if (Tempo is null && ParseDouble(AttrText(sound, "tempo")) is double tempo && tempo > 0)
            {
                Tempo = SequencerProject.ClampTempo(tempo);
            }
        }

        private void ReadHarmony(XElement e, long tick)
        {
            XElement? rootEl = e.Element("root");
            XElement? kind = e.Element("kind");
            if (rootEl is null)
            {
                return;
            }

            XElement? bass = e.Element("bass");
            int? add = e.Elements("degree")
                .Where(d => Text(d, "degree-type") == "add")
                .Select(d => ParseInt(Text(d, "degree-value")))
                .FirstOrDefault();
            string? name = MusicXmlHarmony.ToName(
                Text(rootEl, "root-step") ?? string.Empty,
                ParseInt(Text(rootEl, "root-alter")) ?? 0,
                Text(e, "kind"),
                AttrText(kind, "text"),
                add,
                Text(bass, "bass-step"),
                ParseInt(Text(bass, "bass-alter")) ?? 0);
            if (name is null)
            {
                _notes.Add("読めないコード名は読み込んでいません。");
                return;
            }

            long offset = Ticks(Text(e, "offset"));
            _harmonies.Add((tick + offset, name));
        }

        private void ReadNote(XElement e, long start, long duration)
        {
            if (e.Element("rest") is not null || e.Element("cue") is not null)
            {
                return;
            }

            XElement? pitch = e.Element("pitch");
            if (pitch is null)
            {
                _notes.Add("音の高さのない音符（打楽器など）は読み込んでいません。");
                return;
            }

            int? note = MidiOf(Text(pitch, "step"), ParseDouble(Text(pitch, "alter")) ?? 0, ParseInt(Text(pitch, "octave")));
            if (note is null)
            {
                _notes.Add("範囲外の高さの音符は読み込んでいません。");
                return;
            }

            IEnumerable<XElement> ties = e.Elements("tie").Concat(e.Elements("notations").Elements("tied"));
            bool tieStart = ties.Any(t => AttrText(t, "type") == "start");
            bool tieStop = ties.Any(t => AttrText(t, "type") == "stop");
            int? tabString = ParseInt(Text(e.Element("notations")?.Element("technical"), "string"));
            int velocity = ParseDouble(AttrText(e, "dynamics")) is double dyn
                ? Math.Clamp((int)Math.Round(dyn * 90 / 100), 1, 127)
                : 100;
            int staff = ParseInt(Text(e, "staff")) ?? 1;
            _raw.Add(new RawNote(staff, start, duration, note.Value, velocity, tabString, tieStart, tieStop));
        }
    }

    private sealed class StaffInfo
    {
        public string? Sign { get; set; }

        public int? OctaveChange { get; set; }

        public int? Lines { get; set; }

        public Dictionary<int, int> Tuning { get; } = new();
    }

    private sealed record RawNote(int Staff, long Start, long Duration, int Note, int Velocity, int? String, bool TieStart, bool TieStop);
}
