using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Core.Theme;

namespace MusicSoftware.Shared.Avalonia.Theme;

/// <summary>
/// 配色（<see cref="DawPalette"/>）の Avalonia ブラシ。すべて変更できないブラシなので、どのスレッドからでも使える。
/// XAML からは {x:Static t:ThemeBrushes.TextDim} のように使う（WPF 版の ThemeBrushes と同じ名前）。
/// </summary>
public static class ThemeBrushes
{
    /// <summary>ThemeColor を Avalonia の Color にする。</summary>
    public static Color ToColor(ThemeColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    /// <summary>ThemeColor から変更できないブラシを作る。</summary>
    public static ImmutableSolidColorBrush Create(ThemeColor c) => new(ToColor(c));

    /// <summary>変更できないペンを作る。</summary>
    public static ImmutablePen CreatePen(ThemeColor c, double thickness, PenLineCap lineCap = PenLineCap.Flat) =>
        new(Create(c), thickness, lineCap: lineCap);

    /// <summary>ウィンドウの地</summary>
    public static ImmutableSolidColorBrush Background { get; } = Create(DawPalette.Background);

    /// <summary>パネル・一覧の地</summary>
    public static ImmutableSolidColorBrush Surface { get; } = Create(DawPalette.Surface);

    /// <summary>一段浮いたパネル</summary>
    public static ImmutableSolidColorBrush SurfaceRaised { get; } = Create(DawPalette.SurfaceRaised);

    /// <summary>入力欄の地</summary>
    public static ImmutableSolidColorBrush Input { get; } = Create(DawPalette.Input);

    /// <summary>ボタンの地</summary>
    public static ImmutableSolidColorBrush Control { get; } = Create(DawPalette.Control);

    /// <summary>ボタンにマウスが乗ったとき</summary>
    public static ImmutableSolidColorBrush ControlHover { get; } = Create(DawPalette.ControlHover);

    /// <summary>ボタンを押している間</summary>
    public static ImmutableSolidColorBrush ControlPressed { get; } = Create(DawPalette.ControlPressed);

    /// <summary>暗い枠線</summary>
    public static ImmutableSolidColorBrush Border { get; } = Create(DawPalette.Border);

    /// <summary>明るい枠線</summary>
    public static ImmutableSolidColorBrush BorderLight { get; } = Create(DawPalette.BorderLight);

    /// <summary>文字</summary>
    public static ImmutableSolidColorBrush Text { get; } = Create(DawPalette.Text);

    /// <summary>補足の文字</summary>
    public static ImmutableSolidColorBrush TextDim { get; } = Create(DawPalette.TextDim);

    /// <summary>押せない部品の文字</summary>
    public static ImmutableSolidColorBrush TextDisabled { get; } = Create(DawPalette.TextDisabled);

    /// <summary>明るい地の上の暗い文字</summary>
    public static ImmutableSolidColorBrush TextOnLight { get; } = Create(DawPalette.TextOnLight);

    /// <summary>アクセント（シアン）</summary>
    public static ImmutableSolidColorBrush Accent { get; } = Create(DawPalette.Accent);

    /// <summary>アクセントの薄い塗り（選択行など）</summary>
    public static ImmutableSolidColorBrush AccentSoft { get; } = Create(DawPalette.Accent.WithAlpha(0x40));

    /// <summary>2 番目のアクセント（マゼンタ）</summary>
    public static ImmutableSolidColorBrush Accent2 { get; } = Create(DawPalette.Accent2);

    /// <summary>ミュートのオン</summary>
    public static ImmutableSolidColorBrush Mute { get; } = Create(DawPalette.Mute);

    /// <summary>ソロのオン</summary>
    public static ImmutableSolidColorBrush Solo { get; } = Create(DawPalette.Solo);

    /// <summary>録音</summary>
    public static ImmutableSolidColorBrush Record { get; } = Create(DawPalette.Record);

    /// <summary>注意</summary>
    public static ImmutableSolidColorBrush Warning { get; } = Create(DawPalette.Warning);

    /// <summary>注意の帯の地（注意文を囲む枠の中）</summary>
    public static ImmutableSolidColorBrush WarningBackground { get; } = Create(DawPalette.Warning.Mix(DawPalette.Surface, 0.82));

    /// <summary>エラーの文字</summary>
    public static ImmutableSolidColorBrush Error { get; } = Create(DawPalette.Error);

    /// <summary>成功</summary>
    public static ImmutableSolidColorBrush Success { get; } = Create(DawPalette.Success);

    /// <summary>時刻表示（液晶風）の地</summary>
    public static ImmutableSolidColorBrush LcdBackground { get; } = Create(DawPalette.LcdBackground);

    /// <summary>時刻表示（液晶風）の文字</summary>
    public static ImmutableSolidColorBrush LcdText { get; } = Create(DawPalette.LcdText);

    /// <summary>再生位置の線</summary>
    public static ImmutableSolidColorBrush Playhead { get; } = Create(DawPalette.Playhead);

    /// <summary>レベルメーター（低い）</summary>
    public static ImmutableSolidColorBrush MeterLow { get; } = Create(DawPalette.MeterLow);

    /// <summary>レベルメーター（やや高い）</summary>
    public static ImmutableSolidColorBrush MeterMid { get; } = Create(DawPalette.MeterMid);

    /// <summary>レベルメーター（危ない）</summary>
    public static ImmutableSolidColorBrush MeterHigh { get; } = Create(DawPalette.MeterHigh);

    /// <summary>バスの色</summary>
    public static ImmutableSolidColorBrush Bus { get; } = Create(DawPalette.Bus);

    /// <summary>マスターの色</summary>
    public static ImmutableSolidColorBrush Master { get; } = Create(DawPalette.Master);

    /// <summary>画面を暗くする半透明の幕（処理中の表示の後ろ）</summary>
    public static ImmutableSolidColorBrush Overlay { get; } = Create(ThemeColor.Black.WithAlpha(0xA0));

    /// <summary>上部ツールバーの帯（上から下へのグラデーション）</summary>
    public static IImmutableBrush Band { get; } = new ImmutableLinearGradientBrush(
        new[]
        {
            new ImmutableGradientStop(0, ToColor(DawPalette.BandTop)),
            new ImmutableGradientStop(1, ToColor(DawPalette.BandBottom)),
        },
        startPoint: new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
        endPoint: new global::Avalonia.RelativePoint(0, 1, global::Avalonia.RelativeUnit.Relative));
}
