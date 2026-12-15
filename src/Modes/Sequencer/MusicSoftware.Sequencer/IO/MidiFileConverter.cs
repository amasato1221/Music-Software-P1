using System.Text;
using MusicSoftware.Audio.SoundFonts;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Model;
using NAudio.Midi;
using NoteEvent = MusicSoftware.Sequencer.Model.NoteEvent;

namespace MusicSoftware.Sequencer.IO;

/// <summary>MIDI ファイル読み込みの結果。</summary>
/// <param name="Project">読み込んだプロジェクト</param>
/// <param name="SkippedTracks">トラック数の上限（<see cref="SequencerProject.MaxTracks"/>）を超えたため読み込まなかったトラックの数</param>
public sealed record MidiImportResult(SequencerProject Project, int SkippedTracks)
{
    /// <summary>読み込まなかった情報の種類（「音色の切り替え（プログラムチェンジ）」など。なければ空。Issue #165）</summary>
    public IReadOnlyList<string> DroppedKinds { get; init; } = Array.Empty<string>();
}

/// <summary>
/// SequencerProject ⇔ 標準 MIDI ファイル（SMF）。
/// 読み込みは Type 0 / Type 1（トラックとチャンネルの組ごとに1トラック、チャンネル10はドラム）。保存は Type 1。
/// </summary>
public static class MidiFileConverter
{
    /// <summary>ドラムのチャンネル（1～16 の表記）</summary>
    public const int DrumChannel = 10;

    /// <summary>読み込まなかった種類の名前：音色の切り替え</summary>
    public const string DroppedProgramChange = "音色の切り替え（プログラムチェンジ）";

    /// <summary>読み込まなかった種類の名前：アフタータッチ</summary>
    public const string DroppedAftertouch = "鍵盤を押し込む強さ（アフタータッチ）";

    /// <summary>読み込まなかった種類の名前：システムエクスクルーシブ</summary>
    public const string DroppedSysex = "機器の設定（システムエクスクルーシブ）";

    /// <summary>なめらかに変わる区間を書き出すときの間隔（tick。4分音符＝480 の 1/16）</summary>
    internal const long ControllerStepTicks = 30;

    /// <summary>ドラム以外のトラックに順に割り当てるチャンネル</summary>
    internal static readonly int[] MelodicChannels = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 11, 12, 13, 14, 15, 16 };

    /// <summary>
    /// MIDI に書き出すとき、ほかのトラックとチャンネルを共有することになるトラックの数。
    /// MIDI のチャンネルは 16 しかないため、ドラム以外の MIDI トラックが <see cref="MelodicChannels"/> の数（15）を超えた分は
    /// 先頭のチャンネルから使い回す（トラック上限 32 本、Issue #117）。他のソフトでは音色が混ざることがある。
    /// </summary>
    public static int SharedChannelTrackCount(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        int melodic = project.Tracks.Count(t => !t.IsAudio && !UsesDrumChannel(t));
        return Math.Max(0, melodic - MelodicChannels.Length);
    }

    /// <summary>
    /// 書き出しでドラムのチャンネル（10）を使うか。
    /// GM のドラムキットを選んだトラックは、ドラムの印が無くてもドラムのチャンネルにする。
    /// </summary>
    private static bool UsesDrumChannel(SequencerTrack track) =>
        track.IsDrum || (GmPresets.TryParse(track.InstrumentPreset, out GmPreset gm) && gm.IsDrumKit);

    /// <summary>MIDI ファイルを読み込む。</summary>
    /// <exception cref="InvalidDataException">形式が対応外、または壊れている</exception>
    public static MidiImportResult Import(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        MidiFile file;
        try
        {
            file = new MidiFile(stream, false);
        }
        catch (Exception ex) when (ex is FormatException or EndOfStreamException or ArgumentException or InvalidOperationException)
        {
            throw new InvalidDataException("MIDI ファイルとして読み込めません。", ex);
        }

        if (file.FileFormat is not (0 or 1))
        {
            throw new InvalidDataException($"Type {file.FileFormat} の MIDI ファイルには対応していません（Type 0 / 1 のみ）。");
        }

        double scale = (double)SequencerProject.Ppq / file.DeltaTicksPerQuarterNote;
        long Scale(long t) => (long)Math.Round(t * scale);

        var project = new SequencerProject();
        IEnumerable<MidiEvent> all = Enumerable.Range(0, file.Tracks).SelectMany(i => file.Events[i]);
        TempoEvent? tempo = all.OfType<TempoEvent>().OrderBy(e => e.AbsoluteTime).FirstOrDefault();
        if (tempo is not null)
        {
            project.Tempo = SequencerProject.ClampTempo(Math.Round(60_000_000.0 / tempo.MicrosecondsPerQuarterNote, 2));
        }

        TimeSignatureEvent? sig = all.OfType<TimeSignatureEvent>().OrderBy(e => e.AbsoluteTime).FirstOrDefault();
        if (sig is not null)
        {
            int denominator = 1 << Math.Clamp(sig.Denominator, 0, 6);
            project.Numerator = Math.Clamp(sig.Numerator, 1, 32);
            project.Denominator = SequencerProject.IsValidDenominator(denominator) ? denominator : 4;
        }

        // トラックとチャンネルの組ごとにまとめる（出てきた順）
        var groups = new List<SequencerTrack>();
        var dropped = new SortedSet<string>(StringComparer.Ordinal);
        var droppedControllers = new SortedSet<int>();
        for (int t = 0; t < file.Tracks; t++)
        {
            IList<MidiEvent> events = file.Events[t];
            TextEvent? nameEvent = events.OfType<TextEvent>().FirstOrDefault(e => e.MetaEventType == MetaEventType.SequenceTrackName);
            string? name = nameEvent is null ? null : DecodeText(nameEvent.Data);
            var byChannel = new Dictionary<int, SequencerTrack>();
            var lanes = new Dictionary<(int Channel, string Id), List<AutomationPoint>>();
            foreach (MidiEvent ev in events)
            {
                switch (ev)
                {
                    case NoteOnEvent on when on.CommandCode == MidiCommandCode.NoteOn && on.Velocity > 0:
                        SequencerTrack track = GetTrack(byChannel, groups, on.Channel, name, events);
                        long start = Scale(on.AbsoluteTime);
                        long length = on.OffEvent is null ? SequencerProject.Ppq : Scale(on.OffEvent.AbsoluteTime) - start;
                        track.Notes.Add(new NoteEvent(start, Math.Max(1, length), on.NoteNumber, Math.Clamp(on.Velocity, 1, 127)));
                        break;
                    case ControlChangeEvent cc:
                        ImportControl(cc, Scale(cc.AbsoluteTime), lanes, droppedControllers);
                        break;
                    case PitchWheelChangeEvent pw:
                        ControllerPoints.AddPoint(LanePoints(lanes, pw.Channel, MidiControllerLanes.PitchBend), Scale(pw.AbsoluteTime),
                            MidiControllerLanes.FromPitchBend(pw.Pitch - 8192), MidiControllerLanes.PitchBendCenter);
                        break;
                    case PatchChangeEvent:
                        dropped.Add(DroppedProgramChange);
                        break;
                    case ChannelAfterTouchEvent:
                    case NAudio.Midi.NoteEvent { CommandCode: MidiCommandCode.KeyAfterTouch }:
                        dropped.Add(DroppedAftertouch);
                        break;
                    case SysexEvent:
                        dropped.Add(DroppedSysex);
                        break;
                }
            }

            // ペダル・ピッチベンド・モジュレーションは、同じチャンネルの音があるトラックのレーンにする（音のないチャンネルの分は捨てる）
            foreach (((int channel, string id), List<AutomationPoint> points) in lanes)
            {
                if (byChannel.TryGetValue(channel, out SequencerTrack? owner))
                {
                    owner.Automation.Add(new AutomationLane(id) { Points = points });
                }
            }
        }

        if (droppedControllers.Count > 0)
        {
            dropped.Add($"そのほかのコントロールチェンジ（CC {string.Join(", ", droppedControllers)}）");
        }

        int skipped = Math.Max(0, groups.Count - SequencerProject.MaxTracks);
        project.Tracks.AddRange(groups.Take(SequencerProject.MaxTracks));
        if (project.Tracks.Count == 0)
        {
            project.Tracks.Add(new SequencerTrack { Name = "トラック 1" });
        }

        return new MidiImportResult(project, skipped) { DroppedKinds = dropped.ToList() };
    }

    /// <summary>
    /// MIDI ファイル（Type 1）として書き出す。音声トラックは MIDI にできないので書かない。
    /// GM 音色（「GM: 」「GMドラム: 」）のトラックは音色番号（プログラムチェンジ）も書く。
    /// </summary>
    public static void Export(SequencerProject project, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(stream);
        var collection = new MidiEventCollection(1, project.TicksPerQuarter);
        long end = project.EndTick;
        List<SequencerTrack> midiTracks = project.Tracks.Where(t => !t.IsAudio).ToList();

        // トラック0：テンポと拍子
        collection.AddTrack();
        collection.AddEvent(new TempoEvent((int)Math.Round(60_000_000.0 / project.Tempo), 0), 0);
        collection.AddEvent(new TimeSignatureEvent(0, project.Numerator, (int)Math.Log2(project.Denominator), 24, 8), 0);
        collection.AddEvent(new MetaEvent(MetaEventType.EndTrack, 0, end), 0);

        int melodic = 0;
        for (int i = 0; i < midiTracks.Count; i++)
        {
            SequencerTrack track = midiTracks[i];
            bool hasGm = GmPresets.TryParse(track.InstrumentPreset, out GmPreset gm);
            bool drumChannel = UsesDrumChannel(track);
            int channel = drumChannel ? DrumChannel : MelodicChannels[melodic++ % MelodicChannels.Length];
            int index = i + 1;
            collection.AddTrack();
            collection.AddEvent(new TextEvent(string.Empty, MetaEventType.SequenceTrackName, 0) { Data = Encoding.UTF8.GetBytes(track.Name) }, index);

            // GM 音色なら音色番号を書く（他のソフトでも同じ楽器で鳴るように）。ドラムのチャンネルにはキットだけを書く
            if (hasGm && gm.IsDrumKit == drumChannel)
            {
                collection.AddEvent(new PatchChangeEvent(0, channel, gm.Number), index);
            }

            collection.AddEvent(new ControlChangeEvent(0, channel, MidiController.MainVolume, ToMidi(track.Volume)), index);
            collection.AddEvent(new ControlChangeEvent(0, channel, MidiController.Pan, ToMidi(track.Pan)), index);
            foreach (NoteEvent note in track.Notes.OrderBy(n => n.StartTick))
            {
                var on = new NoteOnEvent(note.StartTick, channel, note.Note, Math.Clamp(note.Velocity, 1, 127), (int)note.LengthTicks);
                collection.AddEvent(on, index);
                collection.AddEvent(on.OffEvent!, index);
            }

            // ペダル・ピッチベンド・モジュレーションのレーン（Issue #165）
            foreach (AutomationLane lane in track.Automation.Where(l => MidiControllerLanes.IsMidiLane(l.ParameterId)))
            {
                foreach ((long tick, double value) in ControllerSamples(lane))
                {
                    collection.AddEvent(ToMidiEvent(lane.ParameterId, tick, channel, value), index);
                }
            }

            collection.AddEvent(new MetaEvent(MetaEventType.EndTrack, 0, end), index);
        }

        collection.PrepareForExport();
        MidiFile.Export(stream, collection);
    }

    /// <summary>
    /// トラック名の文字コードを判定して読む。UTF-8 として正しければ UTF-8、
    /// そうでなければ日本の MIDI ファイルで多い Shift_JIS として読む。
    /// </summary>
    internal static string DecodeText(byte[] data)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(data);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(932).GetString(data);
        }
    }

    private static int ToMidi(float value) => (int)Math.Round(Math.Clamp(value, 0f, 1f) * 127);

    // CC64（ペダル）と CC1（モジュレーション）はレーンに、音量・パン以外のそのほかの番号は捨てた番号として覚える
    private static void ImportControl(ControlChangeEvent cc, long tick, Dictionary<(int, string), List<AutomationPoint>> lanes, SortedSet<int> dropped)
    {
        int number = (int)cc.Controller;
        switch (number)
        {
            case MidiControllerLanes.SustainController:
                ControllerPoints.AddStep(LanePoints(lanes, cc.Channel, MidiControllerLanes.Sustain), tick, MidiControllerLanes.FromControl(number, cc.ControllerValue), 0);
                break;
            case MidiControllerLanes.ModulationController:
                ControllerPoints.AddPoint(LanePoints(lanes, cc.Channel, MidiControllerLanes.Modulation), tick, MidiControllerLanes.FromControl(number, cc.ControllerValue), 0);
                break;
            case (int)MidiController.MainVolume:
            case (int)MidiController.Pan:
                break;
            default:
                dropped.Add(number);
                break;
        }
    }

    private static List<AutomationPoint> LanePoints(Dictionary<(int, string), List<AutomationPoint>> lanes, int channel, string id)
    {
        if (!lanes.TryGetValue((channel, id), out List<AutomationPoint>? points))
        {
            points = new List<AutomationPoint>();
            lanes[(channel, id)] = points;
        }

        return points;
    }

    /// <summary>
    /// レーンを書き出す位置と値の並びにする。点の位置ごとに書き、値が直線で変わる区間は <see cref="ControllerStepTicks"/> おきにも書く
    /// （ペダルは段差だけなので点の位置だけ）。MIDI の値が前と同じになるところは書かない。
    /// </summary>
    internal static IEnumerable<(long Tick, double Value)> ControllerSamples(AutomationLane lane)
    {
        int? last = null;
        IReadOnlyList<AutomationPoint> points = lane.Points;
        for (int i = 0; i < points.Count; i++)
        {
            AutomationPoint p = points[i];
            foreach ((long tick, double value) in Segment(lane.ParameterId, p, i + 1 < points.Count ? points[i + 1] : (AutomationPoint?)null))
            {
                int midi = lane.ParameterId == MidiControllerLanes.PitchBend ? MidiControllerLanes.ToPitchBend(value) : MidiControllerLanes.ToControl(lane.ParameterId, value);
                if (midi != last)
                {
                    last = midi;
                    yield return (tick, value);
                }
            }
        }
    }

    // 点 a と、次の点 b までの途中（ペダルでなく、位置が離れていて値が変わるときだけ）
    private static IEnumerable<(long Tick, double Value)> Segment(string id, AutomationPoint a, AutomationPoint? next)
    {
        yield return (a.Tick, a.Value);
        if (id == MidiControllerLanes.Sustain || next is not { } b || b.Tick <= a.Tick || b.Value == a.Value)
        {
            yield break;
        }

        for (long tick = a.Tick + ControllerStepTicks; tick < b.Tick; tick += ControllerStepTicks)
        {
            yield return (tick, a.Value + ((b.Value - a.Value) * (tick - a.Tick) / (b.Tick - a.Tick)));
        }
    }

    private static MidiEvent ToMidiEvent(string id, long tick, int channel, double value) => id switch
    {
        MidiControllerLanes.PitchBend => new PitchWheelChangeEvent(tick, channel, MidiControllerLanes.ToPitchBend(value) + 8192),
        MidiControllerLanes.Sustain => new ControlChangeEvent(tick, channel, MidiController.Sustain, MidiControllerLanes.ToControl(id, value)),
        _ => new ControlChangeEvent(tick, channel, MidiController.Modulation, MidiControllerLanes.ToControl(id, value)),
    };

    private static SequencerTrack GetTrack(Dictionary<int, SequencerTrack> byChannel, List<SequencerTrack> groups, int channel, string? name, IList<MidiEvent> events)
    {
        if (byChannel.TryGetValue(channel, out SequencerTrack? track))
        {
            return track;
        }

        bool drum = channel == DrumChannel;
        track = new SequencerTrack
        {
            Name = name ?? (drum ? "ドラム" : $"トラック {groups.Count + 1}"),
            IsDrum = drum,

            // ドラム（チャンネル10）は内蔵のドラムキットで鳴らす
            InstrumentPreset = drum ? DrumLibrary.DefaultKitPreset : null,
        };

        // 同じチャンネルの最初の音量・パンを取り込む
        ControlChangeEvent? volume = events.OfType<ControlChangeEvent>().FirstOrDefault(e => e.Channel == channel && e.Controller == MidiController.MainVolume);
        if (volume is not null)
        {
            track.Volume = volume.ControllerValue / 127f;
        }

        ControlChangeEvent? pan = events.OfType<ControlChangeEvent>().FirstOrDefault(e => e.Channel == channel && e.Controller == MidiController.Pan);
        if (pan is not null)
        {
            track.Pan = pan.ControllerValue / 127f;
        }

        byChannel[channel] = track;
        groups.Add(track);
        return track;
    }
}
