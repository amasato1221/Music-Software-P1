using Avalonia.Data.Converters;
using Avalonia.Media;
using MusicSoftware.Sequencer.ViewModels.Mixer;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// ミキサーの帯の色（WPF 版のスタイルのトリガーと同じ決まり）。
/// 名前の帯はトラックならトラック色、バス・マスターは決まった色。帯の地はバスだけ少し明るい。
/// </summary>
public static class MixerStripColors
{
    /// <summary>帯の地の色</summary>
    public static FuncValueConverter<MixerStripViewModel?, IBrush> Background { get; } = new(BackgroundFor);

    /// <summary>名前の帯の色</summary>
    public static FuncValueConverter<MixerStripViewModel?, IBrush> NameBackground { get; } = new(NameBackgroundFor);

    /// <summary>名前の文字の色</summary>
    public static FuncValueConverter<MixerStripViewModel?, IBrush> NameForeground { get; } = new(NameForegroundFor);

    /// <summary>
    /// 名前の帯の色（帯と色の番号の2つを結びつけ、トラックの色を変えたときに描き直す。Issue #168）。
    /// 1つ目が帯でなければ透明。
    /// </summary>
    public static FuncMultiValueConverter<object?, IBrush> NameBackgroundByColor { get; } =
        new(values => NameBackgroundFor(values.FirstOrDefault() as MixerStripViewModel));

    /// <summary>名前の文字の色（<see cref="NameBackgroundByColor"/> と同じく色の番号の変化で描き直す）。</summary>
    public static FuncMultiValueConverter<object?, IBrush> NameForegroundByColor { get; } =
        new(values => NameForegroundFor(values.FirstOrDefault() as MixerStripViewModel));

    /// <summary>帯の地の色（バスだけ少し明るい）。</summary>
    public static IBrush BackgroundFor(MixerStripViewModel? strip) =>
        strip is { IsBus: true } ? ThemeBrushes.SurfaceRaised : ThemeBrushes.Surface;

    /// <summary>名前の帯の色。帯がないときは透明。</summary>
    public static IBrush NameBackgroundFor(MixerStripViewModel? strip) => strip switch
    {
        null => Brushes.Transparent,
        { IsBus: true } => ThemeBrushes.Bus,
        { IsMaster: true } => ThemeBrushes.Master,
        _ => TrackColorConverter.BrushFor(strip.ColorIndex, TrackColorShade.Strip),
    };

    /// <summary>名前の文字の色。帯がないときはふつうの文字色。</summary>
    public static IBrush NameForegroundFor(MixerStripViewModel? strip) => strip switch
    {
        null => ThemeBrushes.Text,
        { IsTrack: true } => TrackColorConverter.BrushFor(strip.ColorIndex, TrackColorShade.Text),
        _ => ThemeBrushes.TextOnLight,
    };
}
