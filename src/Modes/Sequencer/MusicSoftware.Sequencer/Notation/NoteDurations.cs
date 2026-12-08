namespace MusicSoftware.Sequencer.Notation;

/// <summary>音符・休符の種類。</summary>
public enum NoteValue
{
    /// <summary>全音符</summary>
    Whole,

    /// <summary>2分音符</summary>
    Half,

    /// <summary>4分音符</summary>
    Quarter,

    /// <summary>8分音符</summary>
    Eighth,

    /// <summary>16分音符</summary>
    Sixteenth,

    /// <summary>32分音符</summary>
    ThirtySecond,
}

/// <summary>音符・休符1つの長さ。</summary>
/// <param name="Value">種類</param>
/// <param name="Dotted">付点か</param>
/// <param name="Label">表示名（例「付点4分」）</param>
public sealed record NoteDuration(NoteValue Value, bool Dotted, string Label)
{
    /// <summary>長さ（ティック、4分音符＝480）</summary>
    public long Ticks => Dotted ? BaseTicks * 3 / 2 : BaseTicks;

    private long BaseTicks => (Model.SequencerProject.Ppq * 4L) >> (int)Value;

    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>長さを音符の組み合わせに分ける。</summary>
public static class NoteDurations
{
    /// <summary>譜面に書ける長さ（長い順）。いちばん短いのは32分音符（60ティック）</summary>
    public static IReadOnlyList<NoteDuration> All { get; } = new[]
    {
        new NoteDuration(NoteValue.Whole, false, "全音符"),
        new NoteDuration(NoteValue.Half, true, "付点2分"),
        new NoteDuration(NoteValue.Half, false, "2分"),
        new NoteDuration(NoteValue.Quarter, true, "付点4分"),
        new NoteDuration(NoteValue.Quarter, false, "4分"),
        new NoteDuration(NoteValue.Eighth, true, "付点8分"),
        new NoteDuration(NoteValue.Eighth, false, "8分"),
        new NoteDuration(NoteValue.Sixteenth, true, "付点16分"),
        new NoteDuration(NoteValue.Sixteenth, false, "16分"),
        new NoteDuration(NoteValue.ThirtySecond, false, "32分"),
    };

    /// <summary>いちばん短い長さ（ティック）</summary>
    public static long MinTicks => All[^1].Ticks;

    /// <summary>4分音符</summary>
    public static NoteDuration Quarter => All[4];

    /// <summary>
    /// 長さを、書ける長さの組み合わせ（長い順、タイでつなぐ）に分ける。
    /// いちばん短い長さに満たない端数は切り捨てる。
    /// </summary>
    public static IReadOnlyList<NoteDuration> Split(long ticks)
    {
        var result = new List<NoteDuration>();
        long remaining = ticks;
        while (remaining >= MinTicks)
        {
            NoteDuration d = All.First(x => x.Ticks <= remaining);
            result.Add(d);
            remaining -= d.Ticks;
        }

        return result;
    }
}
