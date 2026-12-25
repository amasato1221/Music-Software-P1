using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Views;

/// <summary>マーカーの名前（D-14、Issue #163）。OK なら DialogResult が true。</summary>
public sealed class MarkerNameWindow : Window
{
    private readonly TextBox _nameBox;

    /// <summary>作成する。</summary>
    /// <param name="defaultName">最初に入れておく名前</param>
    public MarkerNameWindow(string defaultName)
    {
        Title = "マーカーの名前";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _nameBox = new TextBox { MaxLength = SongMarker.MaxNameLength, Text = defaultName };
        AutomationProperties.SetName(_nameBox, "マーカーの名前");
        var ok = new Button { Content = "OK", Width = 80, IsDefault = true, Margin = new Thickness(0, 0, 6, 0) };
        ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "キャンセル", Width = 80, IsCancel = true };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(16), MinWidth = 300 };
        panel.Children.Add(new TextBlock { Text = "マーカーの名前（例：Aメロ、サビ）", Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(_nameBox);
        panel.Children.Add(new TextBlock { Text = $"（{SongMarker.MaxNameLength}文字まで）", Foreground = Brushes.Gray, Margin = new Thickness(0, 4, 0, 0) });
        panel.Children.Add(buttons);
        Content = panel;

        Loaded += (_, _) =>
        {
            _nameBox.Focus();
            _nameBox.SelectAll();
        };
    }

    /// <summary>入力された名前</summary>
    public string EnteredName => _nameBox.Text;

    /// <summary>名前を入れてもらう（OK なら入力された名前、キャンセルなら null）。</summary>
    /// <param name="owner">親のウィンドウ</param>
    /// <param name="defaultName">最初に入れておく名前</param>
    public static string? Ask(Window? owner, string defaultName)
    {
        var window = new MarkerNameWindow(defaultName) { Owner = owner };
        return window.ShowDialog() == true ? window.EnteredName : null;
    }
}
