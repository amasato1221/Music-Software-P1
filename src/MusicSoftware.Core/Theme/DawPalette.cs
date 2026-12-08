namespace MusicSoftware.Core.Theme;

/// <summary>
/// アプリ全体の配色（暗いグレー基調の DAW 風。ダークのみ）。
/// アクセントはアプリのアイコン（イコライザー案）のシアンとマゼンタから取り、特定の製品の配色は写さない。
/// 画面（XAML）からは MusicSoftware.Shared.Wpf.Theme.ThemeBrushes を通して使う。
/// </summary>
public static class DawPalette
{
    /// <summary>ウィンドウの地（いちばん暗い面）</summary>
    public static ThemeColor Background { get; } = ThemeColor.FromHex("#1B1C1F");

    /// <summary>パネル・一覧の地</summary>
    public static ThemeColor Surface { get; } = ThemeColor.FromHex("#25272B");

    /// <summary>一段浮いたパネル（見出し・帯）</summary>
    public static ThemeColor SurfaceRaised { get; } = ThemeColor.FromHex("#2F3136");

    /// <summary>上部ツールバーの帯（上側）</summary>
    public static ThemeColor BandTop { get; } = ThemeColor.FromHex("#3B3E44");

    /// <summary>上部ツールバーの帯（下側）</summary>
    public static ThemeColor BandBottom { get; } = ThemeColor.FromHex("#2B2D32");

    /// <summary>入力欄の地（テキストボックスなど、へこんだ面）</summary>
    public static ThemeColor Input { get; } = ThemeColor.FromHex("#151619");

    /// <summary>ボタンなどの地</summary>
    public static ThemeColor Control { get; } = ThemeColor.FromHex("#3A3D44");

    /// <summary>ボタンにマウスが乗ったとき</summary>
    public static ThemeColor ControlHover { get; } = ThemeColor.FromHex("#484C54");

    /// <summary>ボタンを押している間</summary>
    public static ThemeColor ControlPressed { get; } = ThemeColor.FromHex("#26282C");

    /// <summary>暗い枠線（部品の輪郭）</summary>
    public static ThemeColor Border { get; } = ThemeColor.FromHex("#121315");

    /// <summary>明るい枠線（区切り・グループ枠）</summary>
    public static ThemeColor BorderLight { get; } = ThemeColor.FromHex("#4A4E56");

    /// <summary>文字</summary>
    public static ThemeColor Text { get; } = ThemeColor.FromHex("#E3E5E8");

    /// <summary>補足の文字（説明・単位など）</summary>
    public static ThemeColor TextDim { get; } = ThemeColor.FromHex("#9DA2AA");

    /// <summary>押せない部品の文字</summary>
    public static ThemeColor TextDisabled { get; } = ThemeColor.FromHex("#60646C");

    /// <summary>明るい地の上に置く暗い文字</summary>
    public static ThemeColor TextOnLight { get; } = ThemeColor.FromHex("#15161A");

    /// <summary>アクセント（選択中・オンの状態。アイコンのシアン）</summary>
    public static ThemeColor Accent { get; } = ThemeColor.FromHex("#18C4DA");

    /// <summary>2 番目のアクセント（見出しの印など。アイコンのマゼンタ）</summary>
    public static ThemeColor Accent2 { get; } = ThemeColor.FromHex("#E94FCB");

    /// <summary>ミュートのオン</summary>
    public static ThemeColor Mute { get; } = ThemeColor.FromHex("#3E8EDE");

    /// <summary>ソロのオン</summary>
    public static ThemeColor Solo { get; } = ThemeColor.FromHex("#F2B632");

    /// <summary>録音（ボタン・録音中の印）</summary>
    public static ThemeColor Record { get; } = ThemeColor.FromHex("#E5484D");

    /// <summary>注意</summary>
    public static ThemeColor Warning { get; } = ThemeColor.FromHex("#F0A03A");

    /// <summary>エラーの文字（暗い地で読める赤）</summary>
    public static ThemeColor Error { get; } = ThemeColor.FromHex("#FF7A7A");

    /// <summary>成功・オートメーションの線</summary>
    public static ThemeColor Success { get; } = ThemeColor.FromHex("#4CC98F");

    /// <summary>時刻表示（液晶風）の地</summary>
    public static ThemeColor LcdBackground { get; } = ThemeColor.FromHex("#0C1215");

    /// <summary>時刻表示（液晶風）の文字</summary>
    public static ThemeColor LcdText { get; } = ThemeColor.FromHex("#8BEAF5");

    /// <summary>再生位置の線</summary>
    public static ThemeColor Playhead { get; } = ThemeColor.FromHex("#FF6A3D");

    /// <summary>レベルメーター（低い）</summary>
    public static ThemeColor MeterLow { get; } = ThemeColor.FromHex("#3FD07A");

    /// <summary>レベルメーター（やや高い）</summary>
    public static ThemeColor MeterMid { get; } = ThemeColor.FromHex("#F2D23C");

    /// <summary>レベルメーター（危ない）</summary>
    public static ThemeColor MeterHigh { get; } = ThemeColor.FromHex("#F0483E");

    /// <summary>バスの帯の色</summary>
    public static ThemeColor Bus { get; } = ThemeColor.FromHex("#7C8794");

    /// <summary>マスターの帯の色</summary>
    public static ThemeColor Master { get; } = ThemeColor.FromHex("#C9CED6");
}
