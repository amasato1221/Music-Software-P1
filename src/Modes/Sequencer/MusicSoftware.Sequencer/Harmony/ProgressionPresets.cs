using MusicSoftware.Audio.Music;

namespace MusicSoftware.Sequencer.Harmony;

/// <summary>
/// 定番のコード進行の1つ。<see cref="TemplateInC"/> は C メジャーのときのコード進行の文字列
/// （<see cref="ChordProgression"/> と同じ書き方。「|」が小節の区切り）。
/// </summary>
/// <param name="Name">名前（例 王道進行）</param>
/// <param name="Degrees">度数での書き方（例 IV-V-iii-vi）</param>
/// <param name="TemplateInC">C メジャーのときのコード進行</param>
public sealed record ProgressionPreset(string Name, string Degrees, string TemplateInC)
{
    /// <summary>キーとスケールに合わせたコード進行の文字列を作る。</summary>
    /// <param name="keyRoot">キーの主音（0=C～11=B。範囲外は 12 で割った余り）</param>
    /// <param name="scale">キーのスケール（マイナー系なら平行調のメジャーで置く）</param>
    public string ToText(int keyRoot, ScaleType scale) =>
        ProgressionPresets.Transpose(TemplateInC, ProgressionPresets.MajorTonic(keyRoot, scale));

    /// <summary>一覧に出す名前（例 王道進行（IV-V-iii-vi））</summary>
    public override string ToString() => $"{Name}（{Degrees}）";
}

/// <summary>
/// 定番のコード進行の一覧と、キーへの移調。
/// 進行はすべてメジャーキーの度数で持ち、マイナー系のスケールでは主音の短3度上（平行調のメジャー）を基準に置く。
/// 例：A マイナーで小室進行（vi-IV-V-I）なら Am F G C。
/// </summary>
public static class ProgressionPresets
{
    /// <summary>♭ で書くメジャーキーの主音（F B♭ E♭ A♭ D♭ G♭）</summary>
    private const int FlatKeyMask = (1 << 5) | (1 << 10) | (1 << 3) | (1 << 8) | (1 << 1) | (1 << 6);

    /// <summary>すべての定番の進行（一覧に出す順）</summary>
    public static IReadOnlyList<ProgressionPreset> All { get; } = new ProgressionPreset[]
    {
        new("王道進行", "IV-V-iii-vi", "F | G | Em | Am"),
        new("小室進行", "vi-IV-V-I", "Am | F | G | C"),
        new("カノン進行", "I-V-vi-iii-IV-I-IV-V", "C | G | Am | Em | F | C | F | G"),
        new("丸サ進行", "IVM7-III7-vim7-vm7 I7", "FM7 | E7 | Am7 | Gm7 C7"),
        new("ツーファイブワン", "iim7-V7-IM7", "Dm7 | G7 | CM7 | CM7"),
        new("循環進行", "I-vi-ii-V", "C | Am | Dm | G"),
        new("ポップの定番", "I-V-vi-IV", "C | G | Am | F"),
        new("スリーコード", "I-IV-V-I", "C | F | G | C"),
        new("12小節ブルース", "I7-IV7-I7-V7", "C7 | C7 | C7 | C7 | F7 | F7 | C7 | C7 | G7 | F7 | C7 | G7"),
        new("アンダルシア進行", "vi-V-IV-III", "Am | G | F | E"),
    };

    /// <summary>短3度を含み長3度を含まないスケールをマイナー系とみなす。</summary>
    /// <param name="scale">スケール</param>
    public static bool IsMinor(ScaleType scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        return scale.Intervals.Contains(3) && !scale.Intervals.Contains(4);
    }

    /// <summary>進行を置く基準のメジャーキーの主音（マイナー系なら短3度上の平行調）。</summary>
    /// <param name="keyRoot">キーの主音</param>
    /// <param name="scale">キーのスケール</param>
    public static int MajorTonic(int keyRoot, ScaleType scale) =>
        Scales.Mod12(IsMinor(scale) ? keyRoot + 3 : keyRoot);

    /// <summary>そのメジャーキーでは ♭ 系の音名で書くか。</summary>
    /// <param name="majorTonic">メジャーキーの主音（0～11）</param>
    public static bool UsesFlats(int majorTonic) => (FlatKeyMask & (1 << Scales.Mod12(majorTonic))) != 0;

    /// <summary>
    /// C メジャーで書いたコード進行を、主音が majorTonic のメジャーキーへ移調する。
    /// 「|」で区切った小節と空白で区切ったコードの並びはそのまま保ち、コード名でない書き方（- や %）は変えない。
    /// </summary>
    /// <param name="textInC">C メジャーのコード進行</param>
    /// <param name="majorTonic">移調先のメジャーキーの主音（0=C～11=B）</param>
    public static string Transpose(string textInC, int majorTonic)
    {
        ArgumentNullException.ThrowIfNull(textInC);
        int shift = Scales.Mod12(majorTonic);
        bool flats = UsesFlats(shift);
        IEnumerable<string> bars = textInC.Split('|').Select(bar => string.Join(' ',
            bar.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(token => TransposeToken(token, shift, flats))));
        return string.Join(" | ", bars);
    }

    private static string TransposeToken(string token, int shift, bool flats)
    {
        if (!ChordSymbol.TryParse(token, out ChordSymbol? chord))
        {
            return token;
        }

        int? bass = chord.Bass is int b ? b + shift : null;
        return new ChordSymbol(chord.Root + shift, chord.Type, bass).GetName(flats);
    }
}
