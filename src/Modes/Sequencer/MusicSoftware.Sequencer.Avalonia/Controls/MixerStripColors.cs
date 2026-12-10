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

    /// <summary>帯の地の色（バスだけ少し明るい）。</summary>
    public static IBrush BackgroundFor(MixerStripViewModel? strip) =>
        strip is { IsBus: true } ? ThemeBrushes.SurfaceRaised : ThemeBrushes.Surface;

    /// <summary>名前の帯の色。帯がないときは透明。</summary>
    public static IBrush NameBackgroundFor(MixerStripViewModel? strip) => strip switch
    {
        null => Brushes.Transparent,
        { IsBus: true } => ThemeBrushes.Bus,
        { IsMaster: true } => ThemeBrushes.Master,
        _ => TrackColorConverter.BrushFor(strip.Index, TrackColorShade.Strip),
    };

    /// <summary>名前の文字の色。帯がないときはふつうの文字色。</summary>
    public static IBrush NameForegroundFor(MixerStripViewModel? strip) => strip switch
    {
        null => ThemeBrushes.Text,
        { IsTrack: true } => TrackColorConverter.BrushFor(strip.Index, TrackColorShade.Text),
        _ => ThemeBrushes.TextOnLight,
    };
}
