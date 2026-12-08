using System.Windows.Media;
using MusicSoftware.Core.Theme;

namespace MusicSoftware.Shared.Wpf.Theme;

/// <summary>
/// 配色（<see cref="DawPalette"/>）の WPF ブラシ。すべて凍結済みなので、どのスレッドからでも使える。
/// XAML からは {x:Static t:ThemeBrushes.TextDim} のように使う（名前の打ち間違いはビルドで分かる）。
/// </summary>
public static class ThemeBrushes
{
    /// <summary>ThemeColor を WPF の Color にする。</summary>
    public static Color ToColor(ThemeColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    /// <summary>ThemeColor から凍結済みのブラシを作る。</summary>
    public static SolidColorBrush Create(ThemeColor c)
    {
        var brush = new SolidColorBrush(ToColor(c));
        brush.Freeze();
        return brush;
    }

    /// <summary>凍結済みのペンを作る。</summary>
    public static Pen CreatePen(ThemeColor c, double thickness)
    {
        var pen = new Pen(Create(c), thickness);
        pen.Freeze();
        return pen;
    }

    /// <summary>ウィンドウの地</summary>
    public static SolidColorBrush Background { get; } = Create(DawPalette.Background);

    /// <summary>パネル・一覧の地</summary>
    public static SolidColorBrush Surface { get; } = Create(DawPalette.Surface);

    /// <summary>一段浮いたパネル</summary>
    public static SolidColorBrush SurfaceRaised { get; } = Create(DawPalette.SurfaceRaised);

    /// <summary>上部ツールバーの帯（上から下へのグラデーション）</summary>
    public static LinearGradientBrush Band { get; } = CreateBand();

    /// <summary>入力欄の地</summary>
    public static SolidColorBrush Input { get; } = Create(DawPalette.Input);

    /// <summary>ボタンの地</summary>
    public static SolidColorBrush Control { get; } = Create(DawPalette.Control);

    /// <summary>ボタンにマウスが乗ったとき</summary>
    public static SolidColorBrush ControlHover { get; } = Create(DawPalette.ControlHover);

    /// <summary>ボタンを押している間</summary>
    public static SolidColorBrush ControlPressed { get; } = Create(DawPalette.ControlPressed);

    /// <summary>暗い枠線</summary>
    public static SolidColorBrush Border { get; } = Create(DawPalette.Border);

    /// <summary>明るい枠線</summary>
    public static SolidColorBrush BorderLight { get; } = Create(DawPalette.BorderLight);

    /// <summary>文字</summary>
    public static SolidColorBrush Text { get; } = Create(DawPalette.Text);

    /// <summary>補足の文字</summary>
    public static SolidColorBrush TextDim { get; } = Create(DawPalette.TextDim);

    /// <summary>押せない部品の文字</summary>
    public static SolidColorBrush TextDisabled { get; } = Create(DawPalette.TextDisabled);

    /// <summary>明るい地の上の暗い文字</summary>
    public static SolidColorBrush TextOnLight { get; } = Create(DawPalette.TextOnLight);

    /// <summary>アクセント（シアン）</summary>
    public static SolidColorBrush Accent { get; } = Create(DawPalette.Accent);

    /// <summary>アクセントの薄い塗り（選択行など）</summary>
    public static SolidColorBrush AccentSoft { get; } = Create(DawPalette.Accent.WithAlpha(0x40));

    /// <summary>2 番目のアクセント（マゼンタ）</summary>
    public static SolidColorBrush Accent2 { get; } = Create(DawPalette.Accent2);

    /// <summary>ミュートのオン</summary>
    public static SolidColorBrush Mute { get; } = Create(DawPalette.Mute);

    /// <summary>ソロのオン</summary>
    public static SolidColorBrush Solo { get; } = Create(DawPalette.Solo);

    /// <summary>録音</summary>
    public static SolidColorBrush Record { get; } = Create(DawPalette.Record);

    /// <summary>注意</summary>
    public static SolidColorBrush Warning { get; } = Create(DawPalette.Warning);

    /// <summary>注意の帯の地（注意文を囲む枠の中）</summary>
    public static SolidColorBrush WarningBackground { get; } = Create(DawPalette.Warning.Mix(DawPalette.Surface, 0.82));

    /// <summary>エラーの文字</summary>
    public static SolidColorBrush Error { get; } = Create(DawPalette.Error);

    /// <summary>成功</summary>
    public static SolidColorBrush Success { get; } = Create(DawPalette.Success);

    /// <summary>時刻表示（液晶風）の地</summary>
    public static SolidColorBrush LcdBackground { get; } = Create(DawPalette.LcdBackground);

    /// <summary>時刻表示（液晶風）の文字</summary>
    public static SolidColorBrush LcdText { get; } = Create(DawPalette.LcdText);

    /// <summary>再生位置の線</summary>
    public static SolidColorBrush Playhead { get; } = Create(DawPalette.Playhead);

    /// <summary>レベルメーター（低い）</summary>
    public static SolidColorBrush MeterLow { get; } = Create(DawPalette.MeterLow);

    /// <summary>レベルメーター（やや高い）</summary>
    public static SolidColorBrush MeterMid { get; } = Create(DawPalette.MeterMid);

    /// <summary>レベルメーター（危ない）</summary>
    public static SolidColorBrush MeterHigh { get; } = Create(DawPalette.MeterHigh);

    /// <summary>バスの色</summary>
    public static SolidColorBrush Bus { get; } = Create(DawPalette.Bus);

    /// <summary>マスターの色</summary>
    public static SolidColorBrush Master { get; } = Create(DawPalette.Master);

    /// <summary>画面を暗くする半透明の幕（処理中の表示の後ろ）</summary>
    public static SolidColorBrush Overlay { get; } = Create(ThemeColor.Black.WithAlpha(0xA0));

    private static LinearGradientBrush CreateBand()
    {
        var brush = new LinearGradientBrush(ToColor(DawPalette.BandTop), ToColor(DawPalette.BandBottom), 90);
        brush.Freeze();
        return brush;
    }
}
