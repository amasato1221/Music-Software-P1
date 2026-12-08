using System.Globalization;
using System.Windows.Data;

namespace MusicSoftware.Recorder.Views;

/// <summary>true と false を入れ替える（「通常録音」のラジオボタン用）。</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    /// <summary>共通のインスタンス</summary>
    public static InverseBooleanConverter Instance { get; } = new();

    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
