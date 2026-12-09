using System.Globalization;
using Avalonia.Data.Converters;

namespace MusicSoftware.Recorder.Avalonia;

/// <summary>画面の表示に使う値の変換（WPF 版の InverseBooleanConverter・DataTrigger の代わり）。</summary>
public static class RecorderConverters
{
    /// <summary>true と false を入れ替える（「通常録音」のラジオボタン用。書き戻しもできる）。</summary>
    public static IValueConverter Inverse { get; } = new InverseBooleanConverter();

    /// <summary>数が 0 のとき true（「ペダルなし」の表示用）。</summary>
    public static IValueConverter IsZero { get; } = new FuncValueConverter<int, bool>(count => count == 0);
}

/// <summary>true と false を入れ替える。</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}
