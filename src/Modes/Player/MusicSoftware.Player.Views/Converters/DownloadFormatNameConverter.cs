using System.Globalization;
using System.Windows.Data;
using MusicSoftware.Player.Download;

namespace MusicSoftware.Player.Views.Converters;

/// <summary>取り込む形式を表示名にする。</summary>
public sealed class DownloadFormatNameConverter : IValueConverter
{
    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is DownloadFormat format ? format.DisplayName() : string.Empty;

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
