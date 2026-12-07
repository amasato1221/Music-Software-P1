namespace MusicSoftware.Sequencer.Harmony;

/// <summary>スケールの種類（表示名と、主音からの半音数）。</summary>
/// <param name="Name">表示名（例「マイナー」）</param>
/// <param name="Intervals">主音からの半音数（0～11、昇順）</param>
public sealed record ScaleType(string Name, IReadOnlyList<int> Intervals)
{
    /// <summary>音名（0=C～11=B）の集合をビットで表したもの（主音が C のとき）</summary>
    public int Mask { get; } = Intervals.Aggregate(0, (mask, i) => mask | (1 << (i % 12)));

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>選べるスケールの一覧。</summary>
public static class Scales
{
    /// <summary>メジャー（長音階）</summary>
    public static ScaleType Major { get; } = new("メジャー", new[] { 0, 2, 4, 5, 7, 9, 11 });

    /// <summary>ナチュラルマイナー（自然短音階）</summary>
    public static ScaleType NaturalMinor { get; } = new("マイナー", new[] { 0, 2, 3, 5, 7, 8, 10 });

    /// <summary>ハーモニックマイナー（和声的短音階）</summary>
    public static ScaleType HarmonicMinor { get; } = new("ハーモニックマイナー", new[] { 0, 2, 3, 5, 7, 8, 11 });

    /// <summary>メロディックマイナー（旋律的短音階・上行形）</summary>
    public static ScaleType MelodicMinor { get; } = new("メロディックマイナー", new[] { 0, 2, 3, 5, 7, 9, 11 });

    /// <summary>メジャーペンタトニック</summary>
    public static ScaleType MajorPentatonic { get; } = new("メジャーペンタトニック", new[] { 0, 2, 4, 7, 9 });

    /// <summary>マイナーペンタトニック</summary>
    public static ScaleType MinorPentatonic { get; } = new("マイナーペンタトニック", new[] { 0, 3, 5, 7, 10 });

    /// <summary>ブルース</summary>
    public static ScaleType Blues { get; } = new("ブルース", new[] { 0, 3, 5, 6, 7, 10 });

    /// <summary>すべてのスケール（画面の選択肢の順）</summary>
    public static IReadOnlyList<ScaleType> All { get; } = new[] { Major, NaturalMinor, HarmonicMinor, MelodicMinor, MajorPentatonic, MinorPentatonic, Blues };

    /// <summary>表示名から探す。見つからなければ null。</summary>
    public static ScaleType? Find(string? name) => All.FirstOrDefault(s => s.Name == name);

    /// <summary>キー（主音とスケール）にその音が含まれるか。</summary>
    /// <param name="note">ノート番号</param>
    /// <param name="keyRoot">主音（0=C～11=B）</param>
    /// <param name="scale">スケール</param>
    public static bool Contains(int note, int keyRoot, ScaleType scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        return (scale.Mask & (1 << Mod12(note - keyRoot))) != 0;
    }

    internal static int Mod12(int value) => ((value % 12) + 12) % 12;
}
