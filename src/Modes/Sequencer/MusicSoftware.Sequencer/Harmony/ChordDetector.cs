using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Harmony;

/// <summary>
/// MIDI ノートからコード進行を割り出す（コードトラックの自動作成）。
/// 決まった長さ（1小節・半小節・1拍）ごとに区切り、区間で長く鳴っている音名からコードを判定する。
/// 判定できない区間は空ける。隣り合う同じコードは1つにまとめる。精度は目安。
/// </summary>
public static class ChordDetector
{
    /// <summary>
    /// 区間で使う音の下限（区間で最も長く鳴った音名に対する割合）。
    /// これより短い音（経過音・装飾音）は判定に使わない。
    /// </summary>
    public const double MinDurationRatio = 0.25;

    /// <summary>検出の細かさの選択肢（区切る長さを1小節に対する割合の分母で表す。1=1小節、2=半小節、0=1拍）</summary>
    public static IReadOnlyList<KeyValuePair<int, string>> Resolutions { get; } = new[]
    {
        new KeyValuePair<int, string>(1, "1小節ごと"),
        new KeyValuePair<int, string>(2, "半小節ごと"),
        new KeyValuePair<int, string>(0, "1拍ごと"),
    };

    /// <summary>細かさの選択肢から区切る長さ（ティック）を求める。</summary>
    /// <param name="resolution">1=1小節、2=半小節、0=1拍（それ以外は1小節）</param>
    /// <param name="ticksPerBar">1小節のティック数</param>
    /// <param name="ticksPerBeat">1拍のティック数</param>
    public static long SegmentTicks(int resolution, long ticksPerBar, long ticksPerBeat) => resolution switch
    {
        0 => ticksPerBeat,
        2 => Math.Max(1, ticksPerBar / 2),
        _ => ticksPerBar,
    };

    /// <summary>
    /// ノートからコードを割り出す。
    /// </summary>
    /// <param name="notes">ノート（ドラムトラックのノートは渡さないこと）</param>
    /// <param name="segmentTicks">区切る長さ（1以上）</param>
    /// <returns>見つかったコード（位置順）。ノートがなければ空</returns>
    public static IReadOnlyList<ChordRegion> Detect(IEnumerable<NoteEvent> notes, long segmentTicks)
    {
        ArgumentNullException.ThrowIfNull(notes);
        if (segmentTicks <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(segmentTicks));
        }

        NoteEvent[] list = notes.Where(n => n.LengthTicks > 0).ToArray();
        if (list.Length == 0)
        {
            return Array.Empty<ChordRegion>();
        }

        // 最初のノートを含む区間から、最後のノートの終わりまで
        long first = list.Min(n => n.StartTick) / segmentTicks * segmentTicks;
        long end = list.Max(n => n.EndTick);
        var found = new List<ChordRegion>();
        for (long start = first; start < end; start += segmentTicks)
        {
            if (DetectSegment(list, start, start + segmentTicks) is { } chord)
            {
                found.Add(new ChordRegion(start, segmentTicks, chord.Name));
            }
        }

        return ChordTrack.MergeSame(found);
    }

    /// <summary>区間 [from, to) で鳴っている音からコードを判定する（判定できなければ null）。</summary>
    internal static ChordSymbol? DetectSegment(IReadOnlyList<NoteEvent> notes, long from, long to)
    {
        var durations = new long[12];
        int? lowest = null;
        foreach (NoteEvent note in notes)
        {
            long overlap = Math.Min(note.EndTick, to) - Math.Max(note.StartTick, from);
            if (overlap <= 0)
            {
                continue;
            }

            durations[note.Note % 12] += overlap;
        }

        long max = durations.Max();
        if (max == 0)
        {
            return null;
        }

        // 短すぎる音は使わない
        long threshold = (long)Math.Ceiling(max * MinDurationRatio);
        var pitchClasses = new List<int>();
        for (int pc = 0; pc < 12; pc++)
        {
            if (durations[pc] >= threshold)
            {
                pitchClasses.Add(pc);
            }
        }

        // ベース音：使う音名のうち、区間で鳴っている最も低い音
        foreach (NoteEvent note in notes)
        {
            bool sounding = Math.Min(note.EndTick, to) > Math.Max(note.StartTick, from);
            if (sounding && pitchClasses.Contains(note.Note % 12) && (lowest is null || note.Note < lowest))
            {
                lowest = note.Note;
            }
        }

        return ChordIdentifier.IdentifyPitchClasses(pitchClasses, lowest);
    }
}
