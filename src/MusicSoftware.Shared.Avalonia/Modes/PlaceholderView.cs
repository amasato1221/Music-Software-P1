using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Modes;

/// <summary>未実装のモード用の「準備中」画面（WPF 版と同じ）。</summary>
public sealed class PlaceholderView : UserControl
{
    /// <summary>作成する。</summary>
    public PlaceholderView(PlaceholderViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock { Text = viewModel.Title, FontSize = 28, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = "準備中です", FontSize = 18, Margin = new global::Avalonia.Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = viewModel.Message, Foreground = ThemeBrushes.TextDim, Margin = new global::Avalonia.Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        Content = panel;
    }
}

/// <summary>「準備中」のモードを作る（各モードの画面ができるまで使う）。</summary>
public sealed class PlaceholderModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public PlaceholderModeViewFactory(PlaceholderModeModule module)
    {
        Module = module ?? throw new ArgumentNullException(nameof(module));
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control CreateView() => new PlaceholderView((PlaceholderViewModel)Module.ViewModel);
}
