using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Sequencer.Avalonia;

/// <summary>マーカーの名前（D-14、Issue #163。WPF 版の MarkerNameWindow と同じ）。OK なら閉じた結果が true。</summary>
public sealed class MarkerNameWindow : Window
{
    /// <summary>作成する。</summary>
    /// <param name="defaultName">最初に入れておく名前</param>
    public MarkerNameWindow(string defaultName)
    {
        Title = "マーカーの名前";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        NameBox = new TextBox { MaxLength = SongMarker.MaxNameLength, Text = defaultName };
        NameBox.SetValue(global::Avalonia.Automation.AutomationProperties.NameProperty, "マーカーの名前");
        OkButton = new Button { Content = "OK", Width = 80, IsDefault = true };
        CancelButton = new Button { Content = "キャンセル", Width = 80, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        OkButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(OkButton);
        buttons.Children.Add(CancelButton);

        var panel = new StackPanel { Margin = new Thickness(16), MinWidth = 300 };
        panel.Children.Add(new TextBlock { Text = "マーカーの名前（例：Aメロ、サビ）", Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(NameBox);
        panel.Children.Add(new TextBlock { Text = $"（{SongMarker.MaxNameLength}文字まで）", Foreground = ThemeBrushes.TextDim, Margin = new Thickness(0, 4, 0, 0) });
        panel.Children.Add(buttons);
        Content = panel;

        Opened += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    /// <summary>名前の入力欄</summary>
    internal TextBox NameBox { get; }

    /// <summary>OK ボタン</summary>
    internal Button OkButton { get; }

    /// <summary>キャンセルボタン</summary>
    internal Button CancelButton { get; }

    /// <summary>入力された名前</summary>
    public string EnteredName => NameBox.Text ?? string.Empty;

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Close(false);
            e.Handled = true;
        }
    }
}
