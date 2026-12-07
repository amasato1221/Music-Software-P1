namespace MusicSoftware.Audio.Music;

/// <summary>
/// コードの種類（メジャー、m7 など）。ルートからの音程（半音）で構成音を表す。
/// </summary>
/// <param name="Symbol">コード名でルートの後ろに付ける記号（メジャーは空文字）</param>
/// <param name="DisplayName">画面に出す日本語の名前</param>
/// <param name="Intervals">ルートからの音程（半音。0 から昇順）</param>
/// <param name="Aliases">解析で受け付ける別の書き方（Symbol 自身も含む）</param>
public sealed record ChordType(string Symbol, string DisplayName, IReadOnlyList<int> Intervals, IReadOnlyList<string> Aliases)
{
    /// <summary>構成音の音名（0～11、ルート＝0）の集合を表すビット（判定用）</summary>
    public int PitchClassMask { get; } = Intervals.Aggregate(0, (mask, i) => mask | (1 << (i % 12)));
}

/// <summary>コードの種類の一覧（コード表）。</summary>
public static class ChordTypes
{
    private static ChordType T(string symbol, string name, int[] intervals, params string[] aliases) =>
        new(symbol, name, intervals, new[] { symbol }.Concat(aliases).ToArray());

    /// <summary>メジャー（C）</summary>
    public static ChordType Major { get; } = T("", "メジャー", new[] { 0, 4, 7 }, "M", "maj", "Maj");

    /// <summary>マイナー（Cm）</summary>
    public static ChordType Minor { get; } = T("m", "マイナー", new[] { 0, 3, 7 }, "min", "mi", "-");

    /// <summary>セブンス（C7）</summary>
    public static ChordType Seventh { get; } = T("7", "セブンス", new[] { 0, 4, 7, 10 }, "dom7");

    /// <summary>メジャーセブンス（CM7）</summary>
    public static ChordType MajorSeventh { get; } = T("M7", "メジャーセブンス", new[] { 0, 4, 7, 11 }, "maj7", "Maj7", "ma7", "Δ", "Δ7");

    /// <summary>マイナーセブンス（Cm7）</summary>
    public static ChordType MinorSeventh { get; } = T("m7", "マイナーセブンス", new[] { 0, 3, 7, 10 }, "min7", "mi7", "-7");

    /// <summary>マイナーメジャーセブンス（CmM7）</summary>
    public static ChordType MinorMajorSeventh { get; } = T("mM7", "マイナーメジャーセブンス", new[] { 0, 3, 7, 11 }, "mmaj7", "m(maj7)", "minmaj7", "-Δ7");

    /// <summary>シックス（C6）</summary>
    public static ChordType Sixth { get; } = T("6", "シックス", new[] { 0, 4, 7, 9 });

    /// <summary>マイナーシックス（Cm6）</summary>
    public static ChordType MinorSixth { get; } = T("m6", "マイナーシックス", new[] { 0, 3, 7, 9 }, "min6", "-6");

    /// <summary>ディミニッシュ（Cdim）</summary>
    public static ChordType Diminished { get; } = T("dim", "ディミニッシュ", new[] { 0, 3, 6 }, "o", "°");

    /// <summary>ディミニッシュセブンス（Cdim7）</summary>
    public static ChordType DiminishedSeventh { get; } = T("dim7", "ディミニッシュセブンス", new[] { 0, 3, 6, 9 }, "o7", "°7");

    /// <summary>マイナーセブンスフラットファイブ（Cm7-5）</summary>
    public static ChordType HalfDiminished { get; } = T("m7-5", "マイナーセブンスフラットファイブ", new[] { 0, 3, 6, 10 }, "m7b5", "m7(b5)", "m7(-5)", "min7b5", "ø", "ø7");

    /// <summary>オーギュメント（Caug）</summary>
    public static ChordType Augmented { get; } = T("aug", "オーギュメント", new[] { 0, 4, 8 }, "+", "+5");

    /// <summary>オーギュメントセブンス（Caug7）</summary>
    public static ChordType AugmentedSeventh { get; } = T("aug7", "オーギュメントセブンス", new[] { 0, 4, 8, 10 }, "+7", "7+5", "7#5", "7(#5)");

    /// <summary>サスツー（Csus2）</summary>
    public static ChordType Sus2 { get; } = T("sus2", "サスツー", new[] { 0, 2, 7 });

    /// <summary>サスフォー（Csus4）</summary>
    public static ChordType Sus4 { get; } = T("sus4", "サスフォー", new[] { 0, 5, 7 }, "sus");

    /// <summary>セブンスサスフォー（C7sus4）</summary>
    public static ChordType SeventhSus4 { get; } = T("7sus4", "セブンスサスフォー", new[] { 0, 5, 7, 10 }, "7sus");

    /// <summary>アドナインス（Cadd9）</summary>
    public static ChordType Add9 { get; } = T("add9", "アドナインス", new[] { 0, 4, 7, 14 }, "add2");

    /// <summary>マイナーアドナインス（Cmadd9）</summary>
    public static ChordType MinorAdd9 { get; } = T("madd9", "マイナーアドナインス", new[] { 0, 3, 7, 14 }, "m(add9)", "madd2");

    /// <summary>ナインス（C9）</summary>
    public static ChordType Ninth { get; } = T("9", "ナインス", new[] { 0, 4, 7, 10, 14 });

    /// <summary>メジャーナインス（CM9）</summary>
    public static ChordType MajorNinth { get; } = T("M9", "メジャーナインス", new[] { 0, 4, 7, 11, 14 }, "maj9", "Maj9", "Δ9");

    /// <summary>マイナーナインス（Cm9）</summary>
    public static ChordType MinorNinth { get; } = T("m9", "マイナーナインス", new[] { 0, 3, 7, 10, 14 }, "min9", "-9");

    /// <summary>パワーコード（C5）</summary>
    public static ChordType Power { get; } = T("5", "パワーコード", new[] { 0, 7 });

    /// <summary>
    /// すべての種類。並び順は「よく使う・単純なもの」が先。判定で候補が複数あるときは先のものを選ぶ。
    /// </summary>
    public static IReadOnlyList<ChordType> All { get; } = new[]
    {
        Major, Minor, Seventh, MajorSeventh, MinorSeventh, Sixth, MinorSixth, Sus4, Sus2, SeventhSus4,
        Diminished, DiminishedSeventh, HalfDiminished, Augmented, AugmentedSeventh, MinorMajorSeventh,
        Add9, MinorAdd9, Ninth, MajorNinth, MinorNinth, Power,
    };

    private static readonly Dictionary<string, ChordType> ByAlias = All
        .SelectMany(t => t.Aliases.Select(a => (Alias: a, Type: t)))
        .ToDictionary(x => x.Alias, x => x.Type, StringComparer.Ordinal);

    /// <summary>記号（別の書き方を含む）から種類を探す。大文字・小文字は区別する（M と m は意味が違うため）。</summary>
    public static ChordType? FindBySymbol(string? symbol) =>
        symbol is not null && ByAlias.TryGetValue(symbol, out ChordType? type) ? type : null;
}
