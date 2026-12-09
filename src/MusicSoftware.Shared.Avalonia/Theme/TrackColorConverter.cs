using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using MusicSoftware.Core.Theme;

namespace MusicSoftware.Shared.Avalonia.Theme;

/// <summary>トラック色のどの濃さを使うか（WPF 版と同じ）。</summary>
public enum TrackColorShade
{
    /// <summary>そのままの色</summary>
    Base,

    /// <summary>名前の帯の地（少し暗い）</summary>
    Strip,

    /// <summary>中身の地（暗い）</summary>
    Body,

    /// <summary>Strip の上に置く文字色</summary>
    Text,
}

/// <summary>
/// トラック番号（int）をトラック色のブラシにする。番号でないときは透明。
/// 例: Background="{Binding Number, Converter={StaticResource TrackColor}}"
/// </summary>
public sealed class TrackColorConverter : IValueConverter
{
    private static readonly IBrush[,] Cache = BuildCache();

    /// <summary>番号が 1 から数えたものか（false なら 0 から）。既定は true。</summary>
    public bool OneBased { get; set; } = true;

    /// <summary>濃さ。既定はそのままの色。</summary>
    public TrackColorShade Shade { get; set; } = TrackColorShade.Base;

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not int number)
        {
            return Brushes.Transparent;
        }

        return BrushFor(OneBased ? number - 1 : number, Shade);
    }

    /// <summary>0 から数えた番号と濃さのブラシ（使い回し）。負の番号も色の数で回す。</summary>
    public static IBrush BrushFor(int index, TrackColorShade shade)
    {
        int i = index % TrackColors.Count;
        if (i < 0)
        {
            i += TrackColors.Count;
        }

        return Cache[i, (int)shade];
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private static IBrush[,] BuildCache()
    {
        var cache = new IBrush[TrackColors.Count, 4];
        for (int i = 0; i < TrackColors.Count; i++)
        {
            ThemeColor color = TrackColors.ForIndex(i);
            cache[i, (int)TrackColorShade.Base] = ThemeBrushes.Create(color);
            cache[i, (int)TrackColorShade.Strip] = ThemeBrushes.Create(TrackColors.Strip(color));
            cache[i, (int)TrackColorShade.Body] = ThemeBrushes.Create(TrackColors.Body(color));
            cache[i, (int)TrackColorShade.Text] = ThemeBrushes.Create(TrackColors.TextOn(TrackColors.Strip(color)));
        }

        return cache;
    }
}
