namespace MusicSoftware.Core.Theme;

/// <summary>
/// トラックごとの色（トラック一覧の番号の帯、ミキサーの名前の帯、ピアノロールのノートなど）。
/// 12 色を順に使い、13 番目からは最初の色に戻る。
/// </summary>
public static class TrackColors
{
    private static readonly ThemeColor[] Colors =
    {
        ThemeColor.FromHex("#18C4DA"), // シアン
        ThemeColor.FromHex("#E94FCB"), // マゼンタ
        ThemeColor.FromHex("#F2B632"), // 琥珀
        ThemeColor.FromHex("#7BD148"), // 黄緑
        ThemeColor.FromHex("#9B7BF4"), // すみれ
        ThemeColor.FromHex("#FF7F5C"), // さんご
        ThemeColor.FromHex("#2FD4A3"), // 青緑
        ThemeColor.FromHex("#E8D44D"), // 黄
        ThemeColor.FromHex("#4F9BF7"), // 空
        ThemeColor.FromHex("#F2617E"), // ばら
        ThemeColor.FromHex("#46C45A"), // 緑
        ThemeColor.FromHex("#F59B3D"), // 橙
    };

    /// <summary>色の数</summary>
    public static int Count => Colors.Length;

    /// <summary>すべての色（順番どおり）</summary>
    public static IReadOnlyList<ThemeColor> All => Colors;

    /// <summary>0 から数えた番号の色。負の数や色の数以上の数は、色の数で割った余りで選ぶ。</summary>
    public static ThemeColor ForIndex(int index)
    {
        int i = index % Colors.Length;
        if (i < 0)
        {
            i += Colors.Length;
        }

        return Colors[i];
    }

    /// <summary>1 から数えた番号（トラック番号）の色。</summary>
    public static ThemeColor ForNumber(int number) => ForIndex(number - 1);

    /// <summary>名前の帯などの地にする少し暗い色（文字を読みやすくする）。</summary>
    public static ThemeColor Strip(ThemeColor color) => color.Darken(0.35);

    /// <summary>リージョン・ノートの中身の地にする暗い色。</summary>
    public static ThemeColor Body(ThemeColor color) => color.Darken(0.6);

    /// <summary>
    /// ノートの色。強さ（ベロシティ 0～127。範囲外は収める）が強いほどトラックの色そのままに、弱いほど暗くする。
    /// </summary>
    public static ThemeColor Note(ThemeColor color, int velocity)
    {
        int v = Math.Clamp(velocity, 0, 127);
        return color.Darken(0.55 * (127 - v) / 127.0);
    }

    /// <summary>この色を地にしたときの文字色（白っぽい文字か黒っぽい文字）。</summary>
    public static ThemeColor TextOn(ThemeColor color) => color.ReadableText(DawPalette.Text, DawPalette.TextOnLight);
}
