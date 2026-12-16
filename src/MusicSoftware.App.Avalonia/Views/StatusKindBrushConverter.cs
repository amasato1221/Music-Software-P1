using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using MusicSoftware.Core.Services;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>お知らせの種類を文字の色にする（注意は橙、失敗は赤、情報はふつうの文字の色）。</summary>
public sealed class StatusKindBrushConverter : IValueConverter
{
    /// <summary>共有のインスタンス（XAML から {x:Static} で使う）</summary>
    public static StatusKindBrushConverter Instance { get; } = new();

    /// <summary>種類に合う色を返す。</summary>
    public static IBrush BrushOf(StatusKind kind) => kind switch
    {
        StatusKind.Warning => ThemeBrushes.Warning,
        StatusKind.Error => ThemeBrushes.Error,
        _ => ThemeBrushes.Text,
    };

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        BrushOf(value is StatusKind kind ? kind : StatusKind.Info);

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
