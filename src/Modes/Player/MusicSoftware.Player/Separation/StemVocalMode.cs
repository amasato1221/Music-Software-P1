namespace MusicSoftware.Player.Separation;

/// <summary>分離する曲にボーカルがあるか（ボーカルのない曲＝インスト曲への対応）。</summary>
public enum StemVocalMode
{
    /// <summary>自動判定。分離したあと、ボーカルがとても小さければ「その他」にまとめて3つで保存する。</summary>
    Auto = 0,

    /// <summary>ボーカルあり。いつも4つで保存する（これまでどおり）。</summary>
    Present = 1,

    /// <summary>ボーカルなし（インスト曲）。ボーカルとして出た音を「その他」に足し戻して3つで保存する。</summary>
    Absent = 2,
}

/// <summary>ボーカルの扱いの名前と判定の基準。</summary>
public static class StemVocalModes
{
    /// <summary>
    /// 自動判定で「ボーカルなし」とみなす、ボーカルの大きさの割合（全パートの音の強さ（2乗和）に対するボーカルの割合）。
    /// 0.01 は全体より約 20dB 小さい。仮の値で、実際の曲での手動テスト（SM-36〜）で調整する。
    /// </summary>
    public const double AutoAbsentEnergyRatio = 0.01;

    /// <summary>画面に出す順のすべての選択肢</summary>
    public static IReadOnlyList<StemVocalMode> All { get; } = [StemVocalMode.Auto, StemVocalMode.Present, StemVocalMode.Absent];

    /// <summary>画面に出す名前</summary>
    public static string DisplayName(StemVocalMode mode) => mode switch
    {
        StemVocalMode.Auto => "自動判定",
        StemVocalMode.Present => "あり",
        StemVocalMode.Absent => "なし（インスト曲）",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>
    /// 自動判定で「ボーカルなし」とみなすか。全体が無音（0）のときは、分けても意味がないので「なし」とみなす。
    /// </summary>
    /// <param name="vocalEnergy">ボーカルの音の強さ（2乗和）</param>
    /// <param name="totalEnergy">全パートの音の強さ（2乗和）</param>
    public static bool IsVocalAbsent(double vocalEnergy, double totalEnergy) =>
        totalEnergy <= 0 || vocalEnergy < totalEnergy * AutoAbsentEnergyRatio;
}
