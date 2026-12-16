using System.Globalization;
using System.Text;
using System.Xml;
using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.IO;

/// <summary>MusicXML の書き出しの指定。</summary>
/// <param name="GridTicks">音の位置と長さを揃える細かさ（楽譜欄の「表示の細かさ」と同じ値）</param>
/// <param name="TabTrack">TAB譜も付けるトラック（楽譜欄で TAB を表示しているトラック。付けないなら null）</param>
/// <param name="Title">曲名（空なら書かない）</param>
public sealed record MusicXmlExportOptions(int GridTicks = ScoreBuilder.DefaultGridTicks, SequencerTrack? TabTrack = null, string Title = "");

/// <summary>
/// プロジェクトを MusicXML 4.0（score-partwise、圧縮しない .musicxml）に書き出す。
/// ドラム以外の MIDI トラックをそれぞれ1パートにし、楽譜欄と同じ譜面（<see cref="ScoreBuilder"/> でグリッドに揃えたもの）を書く。
/// コードトラックのコード名は最初のパートの上に書く。TAB譜は指定したトラックのパートに五線とは別の譜表として足す。
/// </summary>
public static class MusicXmlExporter
{
    /// <summary>ファイルの種類（保存のダイアログ用）</summary>
    public const string Filter = "MusicXML (*.musicxml)|*.musicxml|MusicXML (*.xml)|*.xml";

    /// <summary>既定の拡張子</summary>
    public const string Extension = ".musicxml";

    private static readonly string[] StepLetters = { "C", "D", "E", "F", "G", "A", "B" };

    private static readonly string[] TypeNames = { "whole", "half", "quarter", "eighth", "16th", "32nd" };

    /// <summary>書き出すトラック（ドラム以外の MIDI トラック、並び順のまま）。</summary>
    public static IReadOnlyList<SequencerTrack> ExportableTracks(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Tracks.Where(t => !t.IsAudio && !t.IsDrum).ToList();
    }

    /// <summary>
    /// MusicXML を書き出す。書き出したパートの数を返す。書き出せるトラックがなければ <see cref="InvalidOperationException"/>。
    /// </summary>
    /// <param name="project">プロジェクト</param>
    /// <param name="stream">書き込む先（閉じない）</param>
    /// <param name="options">指定（null なら既定）</param>
    public static int Export(SequencerProject project, Stream stream, MusicXmlExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new MusicXmlExportOptions();
        IReadOnlyList<SequencerTrack> tracks = ExportableTracks(project);
        if (tracks.Count == 0)
        {
            throw new InvalidOperationException("書き出せるトラックがありません（ドラムと音声トラックは MusicXML に書き出しません）。");
        }

        var parts = tracks.Select(t => new PartData(t, ScoreBuilder.Build(project, t, options.GridTicks), BuildTab(project, t, options))).ToList();
        BarTimeline timeline = project.BuildTimeline();
        int measureCount = MeasureCount(project, parts, timeline);
        ScaleTypeInfo key = KeyOf(project);

        var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), CloseOutput = false };
        using XmlWriter w = XmlWriter.Create(stream, settings);
        w.WriteStartDocument(false);
        w.WriteDocType("score-partwise", "-//Recordare//DTD MusicXML 4.0 Partwise//EN", "http://www.musicxml.org/dtds/partwise.dtd", null);
        w.WriteStartElement("score-partwise");
        w.WriteAttributeString("version", "4.0");
        if (!string.IsNullOrWhiteSpace(options.Title))
        {
            w.WriteStartElement("work");
            w.WriteElementString("work-title", options.Title.Trim());
            w.WriteEndElement();
        }

        w.WriteStartElement("identification");
        w.WriteStartElement("encoding");
        w.WriteElementString("software", "MusicSoftware P1");
        w.WriteEndElement();
        w.WriteEndElement();

        w.WriteStartElement("part-list");
        for (int p = 0; p < parts.Count; p++)
        {
            w.WriteStartElement("score-part");
            w.WriteAttributeString("id", PartId(p));
            w.WriteElementString("part-name", parts[p].Track.Name);
            w.WriteEndElement();
        }

        w.WriteEndElement();

        for (int p = 0; p < parts.Count; p++)
        {
            w.WriteStartElement("part");
            w.WriteAttributeString("id", PartId(p));
            for (int m = 0; m < measureCount; m++)
            {
                WriteMeasure(w, project, parts[p], m, timeline, key, p == 0);
            }

            w.WriteEndElement();
        }

        w.WriteEndElement();
        w.WriteEndDocument();
        return parts.Count;
    }

    /// <summary>
    /// 書き出す小節の数（いちばん後ろの音・コードの終わりまで。最低1小節）。拍子の変化点（Issue #164）は小節の換算で数える。
    /// </summary>
    internal static int MeasureCount(SequencerProject project, IReadOnlyList<PartData> parts, BarTimeline timeline)
    {
        int grid = parts[0].Score.GridTicks;
        long last = parts
            .SelectMany(p => p.Track.Notes)
            .Select(n => Math.Max(Quantizer.Round(n.StartTick, grid) + grid, Quantizer.Round(n.EndTick, grid)))
            .Concat(parts.SelectMany(p => p.Track.Notation.ChordDiagrams).Select(d => d.Tick + 1))
            .Concat(project.ChordTrack.Select(r => r.EndTick))
            .DefaultIfEmpty(0)
            .Max();
        return (int)Math.Max(1, timeline.BarIndexAt(timeline.CeilingToBar(last)));
    }

    /// <summary>TAB譜を付けるトラックなら、全部の音を1つの五線に書いた譜面（TAB の譜表のリズム用）を作る。</summary>
    private static ScoreDocument? BuildTab(SequencerProject project, SequencerTrack track, MusicXmlExportOptions options)
    {
        if (!ReferenceEquals(track, options.TabTrack))
        {
            return null;
        }

        var single = new SequencerTrack
        {
            Name = track.Name,
            Notes = track.Notes,
            Notation = new TrackNotation
            {
                Clef = ClefMode.Treble8vb,
                TuningName = track.Notation.TuningName,
                TuningNotes = track.Notation.TuningNotes,
            },
        };
        return ScoreBuilder.Build(project, single, options.GridTicks);
    }

    private static string PartId(int index) => "P" + (index + 1).ToString(CultureInfo.InvariantCulture);

    private static ScaleTypeInfo KeyOf(SequencerProject project)
    {
        ScaleType scale = Scales.Find(project.ScaleName) ?? Scales.Major;
        return new ScaleTypeInfo(KeySignature.FifthsFor(project.KeyRoot, scale), KeySignature.IsMinor(scale));
    }

    private static void WriteMeasure(XmlWriter w, SequencerProject project, PartData part, int m, BarTimeline timeline, ScaleTypeInfo key, bool isFirstPart)
    {
        long start = timeline.BarStart(m);
        long bar = timeline.BarLength(m);
        w.WriteStartElement("measure");
        w.WriteAttributeString("number", (m + 1).ToString(CultureInfo.InvariantCulture));
        IReadOnlyList<StaffKind> staves = part.Score.Staves;
        int staffCount = staves.Count + (part.Tab is null ? 0 : 1);
        if (m == 0)
        {
            WriteAttributes(w, project, part, key, staffCount);
            if (isFirstPart)
            {
                WriteTempo(w, project.Tempo, 0);
            }
        }
        else if (timeline.MeterOfBar(m) != timeline.MeterOfBar(m - 1))
        {
            // 途中で拍子が変わる小節（Issue #164）は、その小節の頭に拍子だけを書く
            (int num, int den) = timeline.MeterOfBar(m);
            w.WriteStartElement("attributes");
            WriteTime(w, num, den);
            w.WriteEndElement();
        }

        if (isFirstPart)
        {
            // 途中のテンポの変化（Issue #164）。小節の頭でなければ offset でずらす
            foreach (TempoChange change in project.TempoChanges.OrderBy(c => c.Tick).ToList())
            {
                if (change.Tick > 0 && change.Tick >= start && change.Tick < start + bar)
                {
                    WriteTempo(w, change.Bpm, change.Tick - start);
                }
            }
        }

        var chords = isFirstPart
            ? project.ChordTrack.Where(r => r.StartTick >= start && r.StartTick < start + bar).OrderBy(r => r.StartTick).ToList()
            : new List<ChordRegion>();
        for (int s = 0; s < staves.Count; s++)
        {
            if (s > 0)
            {
                WriteBackup(w, bar);
            }

            IReadOnlyList<ScoreElement> elements = m < part.Score.Measures.Count ? part.Score.Measures[m].Staves[s] : Array.Empty<ScoreElement>();
            WriteElements(w, elements, staves[s], s + 1, staffCount, bar, start, s == 0 ? chords : null, key.Fifths < 0, null);
        }

        if (part.Tab is { } tab)
        {
            WriteBackup(w, bar);
            IReadOnlyList<ScoreElement> elements = m < tab.Measures.Count ? tab.Measures[m].Staves[0] : Array.Empty<ScoreElement>();
            Dictionary<NoteEvent, FretPosition?> frets = part.Score.Measures
                .SelectMany(x => x.TabNotes)
                .GroupBy(t => t.Source)
                .ToDictionary(g => g.Key, g => g.First().Position);
            WriteElements(w, elements, StaffKind.Treble8vb, staffCount, staffCount, bar, start, null, key.Fifths < 0, frets);
        }

        w.WriteEndElement();
    }

    private static void WriteAttributes(XmlWriter w, SequencerProject project, PartData part, ScaleTypeInfo key, int staffCount)
    {
        w.WriteStartElement("attributes");
        w.WriteElementString("divisions", SequencerProject.Ppq.ToString(CultureInfo.InvariantCulture));
        w.WriteStartElement("key");
        w.WriteElementString("fifths", key.Fifths.ToString(CultureInfo.InvariantCulture));
        w.WriteElementString("mode", key.IsMinor ? "minor" : "major");
        w.WriteEndElement();
        WriteTime(w, project.Numerator, project.Denominator);
        if (staffCount > 1)
        {
            w.WriteElementString("staves", staffCount.ToString(CultureInfo.InvariantCulture));
        }

        for (int s = 0; s < part.Score.Staves.Count; s++)
        {
            WriteClef(w, part.Score.Staves[s], staffCount > 1 ? s + 1 : null);
        }

        if (part.Tab is not null)
        {
            w.WriteStartElement("clef");
            w.WriteAttributeString("number", staffCount.ToString(CultureInfo.InvariantCulture));
            w.WriteElementString("sign", "TAB");
            w.WriteElementString("line", "5");
            w.WriteEndElement();
            WriteStaffDetails(w, part.Score.Tuning, staffCount, key.Fifths < 0);
        }

        w.WriteEndElement();
    }

    private static void WriteClef(XmlWriter w, StaffKind kind, int? number)
    {
        w.WriteStartElement("clef");
        if (number is int n)
        {
            w.WriteAttributeString("number", n.ToString(CultureInfo.InvariantCulture));
        }

        w.WriteElementString("sign", kind == StaffKind.Bass ? "F" : "G");
        w.WriteElementString("line", kind == StaffKind.Bass ? "4" : "2");
        if (kind == StaffKind.Treble8vb)
        {
            w.WriteElementString("clef-octave-change", "-1");
        }

        w.WriteEndElement();
    }

    /// <summary>TAB の譜表の線の数と開放弦（MusicXML の line 1 はいちばん下の線＝いちばん低い弦）。</summary>
    private static void WriteStaffDetails(XmlWriter w, IReadOnlyList<int> tuning, int number, bool useFlats)
    {
        w.WriteStartElement("staff-details");
        w.WriteAttributeString("number", number.ToString(CultureInfo.InvariantCulture));
        w.WriteElementString("staff-lines", tuning.Count.ToString(CultureInfo.InvariantCulture));
        for (int line = 1; line <= tuning.Count; line++)
        {
            int note = tuning[tuning.Count - line];
            SpelledPitch p = PitchSpeller.Spell(note, useFlats ? -1 : 0);
            w.WriteStartElement("staff-tuning");
            w.WriteAttributeString("line", line.ToString(CultureInfo.InvariantCulture));
            w.WriteElementString("tuning-step", StepLetters[p.Step]);
            if (p.Alter != 0)
            {
                w.WriteElementString("tuning-alter", p.Alter.ToString(CultureInfo.InvariantCulture));
            }

            w.WriteElementString("tuning-octave", p.Octave.ToString(CultureInfo.InvariantCulture));
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    private static void WriteTime(XmlWriter w, int numerator, int denominator)
    {
        w.WriteStartElement("time");
        w.WriteElementString("beats", numerator.ToString(CultureInfo.InvariantCulture));
        w.WriteElementString("beat-type", denominator.ToString(CultureInfo.InvariantCulture));
        w.WriteEndElement();
    }

    private static void WriteTempo(XmlWriter w, double tempo, long offset)
    {
        string bpm = SequencerProject.ClampTempo(tempo).ToString("0.##", CultureInfo.InvariantCulture);
        w.WriteStartElement("direction");
        w.WriteAttributeString("placement", "above");
        w.WriteStartElement("direction-type");
        w.WriteStartElement("metronome");
        w.WriteElementString("beat-unit", "quarter");
        w.WriteElementString("per-minute", bpm);
        w.WriteEndElement();
        w.WriteEndElement();
        if (offset > 0)
        {
            w.WriteElementString("offset", offset.ToString(CultureInfo.InvariantCulture));
        }

        w.WriteStartElement("sound");
        w.WriteAttributeString("tempo", bpm);
        w.WriteEndElement();
        w.WriteEndElement();
    }

    private static void WriteBackup(XmlWriter w, long bar)
    {
        w.WriteStartElement("backup");
        w.WriteElementString("duration", bar.ToString(CultureInfo.InvariantCulture));
        w.WriteEndElement();
    }

    /// <summary>1つの譜表の1小節分を書く。小節がない（ほかのパートより短い）ときは小節休符にする。</summary>
    private static void WriteElements(
        XmlWriter w,
        IReadOnlyList<ScoreElement> elements,
        StaffKind kind,
        int staff,
        int staffCount,
        long bar,
        long measureStart,
        IReadOnlyList<ChordRegion>? chords,
        bool useFlats,
        Dictionary<NoteEvent, FretPosition?>? frets)
    {
        int written = 0;
        if (elements.Count == 0)
        {
            WriteHarmonies(w, chords, measureStart, measureStart + bar, ref written, useFlats);
            WriteMeasureRest(w, bar, staff, staffCount);
            return;
        }

        foreach (ScoreElement e in elements)
        {
            long end = e.IsMeasureRest ? measureStart + bar : e.StartTick + e.Duration.Ticks;
            WriteHarmonies(w, chords, e.StartTick, end, ref written, useFlats);
            if (e.IsMeasureRest)
            {
                WriteMeasureRest(w, bar, staff, staffCount);
                continue;
            }

            if (e.IsRest)
            {
                w.WriteStartElement("note");
                w.WriteStartElement("rest");
                w.WriteEndElement();
                WriteDurationAndType(w, e, staff, staffCount);
                w.WriteEndElement();
                continue;
            }

            for (int h = 0; h < e.Heads.Count; h++)
            {
                WriteHead(w, e, e.Heads[h], h > 0, kind, staff, staffCount, frets);
            }
        }
    }

    /// <summary>この音符の間に始まるコード名を、音符の前に書く（音符の開始からずれていれば offset で示す）。</summary>
    private static void WriteHarmonies(XmlWriter w, IReadOnlyList<ChordRegion>? chords, long from, long to, ref int written, bool useFlats)
    {
        if (chords is null)
        {
            return;
        }

        while (written < chords.Count && chords[written].StartTick < to)
        {
            ChordRegion region = chords[written];
            written++;
            if (MusicXmlHarmony.ToParts(region.Name, useFlats) is not { } parts)
            {
                continue;
            }

            w.WriteStartElement("harmony");
            w.WriteStartElement("root");
            w.WriteElementString("root-step", parts.RootStep);
            if (parts.RootAlter != 0)
            {
                w.WriteElementString("root-alter", parts.RootAlter.ToString(CultureInfo.InvariantCulture));
            }

            w.WriteEndElement();
            w.WriteStartElement("kind");
            w.WriteAttributeString("text", parts.KindText);
            w.WriteString(parts.Kind);
            w.WriteEndElement();
            if (parts.BassStep is not null)
            {
                w.WriteStartElement("bass");
                w.WriteElementString("bass-step", parts.BassStep);
                if (parts.BassAlter != 0)
                {
                    w.WriteElementString("bass-alter", parts.BassAlter.ToString(CultureInfo.InvariantCulture));
                }

                w.WriteEndElement();
            }

            if (parts.AddDegree is int degree)
            {
                w.WriteStartElement("degree");
                w.WriteElementString("degree-value", degree.ToString(CultureInfo.InvariantCulture));
                w.WriteElementString("degree-alter", "0");
                w.WriteElementString("degree-type", "add");
                w.WriteEndElement();
            }

            long offset = Math.Max(0, region.StartTick - from);
            if (offset > 0)
            {
                w.WriteElementString("offset", offset.ToString(CultureInfo.InvariantCulture));
            }

            w.WriteEndElement();
        }
    }

    private static void WriteMeasureRest(XmlWriter w, long bar, int staff, int staffCount)
    {
        w.WriteStartElement("note");
        w.WriteStartElement("rest");
        w.WriteAttributeString("measure", "yes");
        w.WriteEndElement();
        w.WriteElementString("duration", bar.ToString(CultureInfo.InvariantCulture));
        w.WriteElementString("voice", staff.ToString(CultureInfo.InvariantCulture));
        if (staffCount > 1)
        {
            w.WriteElementString("staff", staff.ToString(CultureInfo.InvariantCulture));
        }

        w.WriteEndElement();
    }

    private static void WriteHead(XmlWriter w, ScoreElement e, ScoreHead head, bool isChord, StaffKind kind, int staff, int staffCount, Dictionary<NoteEvent, FretPosition?>? frets)
    {
        w.WriteStartElement("note");
        if (isChord)
        {
            w.WriteStartElement("chord");
            w.WriteEndElement();
        }

        // MusicXML の音の高さは実音で書く（8va bassa のト音記号は clef-octave-change が示す）
        int octave = head.Pitch.Octave - (kind == StaffKind.Treble8vb ? 1 : 0);
        w.WriteStartElement("pitch");
        w.WriteElementString("step", StepLetters[head.Pitch.Step]);
        if (head.Pitch.Alter != 0)
        {
            w.WriteElementString("alter", head.Pitch.Alter.ToString(CultureInfo.InvariantCulture));
        }

        w.WriteElementString("octave", octave.ToString(CultureInfo.InvariantCulture));
        w.WriteEndElement();
        w.WriteElementString("duration", e.Duration.Ticks.ToString(CultureInfo.InvariantCulture));
        if (head.TiedFromPrevious)
        {
            WriteTie(w, "tie", "stop");
        }

        if (e.TieToNext)
        {
            WriteTie(w, "tie", "start");
        }

        w.WriteElementString("voice", staff.ToString(CultureInfo.InvariantCulture));
        WriteType(w, e.Duration);
        if (head.Accidental != Accidental.None && frets is null)
        {
            w.WriteElementString("accidental", head.Accidental switch
            {
                Accidental.Sharp => "sharp",
                Accidental.Flat => "flat",
                _ => "natural",
            });
        }

        if (frets is null)
        {
            w.WriteElementString("stem", e.StemUp ? "up" : "down");
        }

        if (staffCount > 1)
        {
            w.WriteElementString("staff", staff.ToString(CultureInfo.InvariantCulture));
        }

        // TAB の譜表の音はすべて元の譜面の TAB の数字にある（弾けない音は null）
        FretPosition? position = frets is null ? null : frets[head.Source];
        if (head.TiedFromPrevious || e.TieToNext || position is not null)
        {
            w.WriteStartElement("notations");
            if (head.TiedFromPrevious)
            {
                WriteTie(w, "tied", "stop");
            }

            if (e.TieToNext)
            {
                WriteTie(w, "tied", "start");
            }

            if (position is { } fp)
            {
                w.WriteStartElement("technical");
                w.WriteElementString("string", fp.StringNumber.ToString(CultureInfo.InvariantCulture));
                w.WriteElementString("fret", fp.Fret.ToString(CultureInfo.InvariantCulture));
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    private static void WriteDurationAndType(XmlWriter w, ScoreElement e, int staff, int staffCount)
    {
        w.WriteElementString("duration", e.Duration.Ticks.ToString(CultureInfo.InvariantCulture));
        w.WriteElementString("voice", staff.ToString(CultureInfo.InvariantCulture));
        WriteType(w, e.Duration);
        if (staffCount > 1)
        {
            w.WriteElementString("staff", staff.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void WriteType(XmlWriter w, NoteDuration duration)
    {
        w.WriteElementString("type", TypeNames[(int)duration.Value]);
        if (duration.Dotted)
        {
            w.WriteStartElement("dot");
            w.WriteEndElement();
        }
    }

    private static void WriteTie(XmlWriter w, string name, string type)
    {
        w.WriteStartElement(name);
        w.WriteAttributeString("type", type);
        w.WriteEndElement();
    }

    /// <summary>1パート分の材料。</summary>
    internal sealed record PartData(SequencerTrack Track, ScoreDocument Score, ScoreDocument? Tab);

    private readonly record struct ScaleTypeInfo(int Fifths, bool IsMinor);
}
