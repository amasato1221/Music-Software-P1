using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MusicSoftware.Core.Services;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Services;

/// <summary>
/// 失敗のエラー表示（Issue #162、詳細設計書 2.30）。何ができなかったか・原因・対処を出し、
/// 英語の元の文は「詳しい内容」を開いたときだけ見せる（コピーして意見・要望に貼れる）。
/// 標準の MessageBox は開け閉めできる欄を持てないため自前で持つ。
/// </summary>
public sealed class ErrorWindow : Window
{
    /// <summary>作成する。</summary>
    /// <param name="title">タイトル</param>
    /// <param name="message">何ができなかったか・原因・対処（<see cref="FailureExplainer.Compose"/> の文）</param>
    /// <param name="detail">詳しい内容（<see cref="FailureExplainer.TechnicalDetail"/> の文）</param>
    public ErrorWindow(string title, string message, string detail)
    {
        Title = title;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        OkButton = new Button { Content = "OK", IsDefault = true, IsCancel = true, MinWidth = 80, Padding = new Thickness(12, 4, 12, 4) };
        OkButton.Click += (_, _) => Close();
        CopyButton = new Button { Content = "詳しい内容をコピー", Padding = new Thickness(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        CopyButton.Click += (_, _) => Copy(detail);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(OkButton);

        DetailText = new TextBox
        {
            Text = detail,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 160,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            FontFamily = new FontFamily("Consolas"),
        };
        var detailPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        detailPanel.Children.Add(DetailText);
        detailPanel.Children.Add(CopyButton);
        DetailExpander = new Expander { Header = "詳しい内容", Content = detailPanel, IsExpanded = false, Margin = new Thickness(0, 12, 0, 0) };

        var mark = new TextBlock
        {
            Text = "×",
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            Foreground = ThemeBrushes.Error,
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        MessageText = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        var text = new StackPanel();
        text.Children.Add(MessageText);
        text.Children.Add(DetailExpander);
        var body = new DockPanel();
        DockPanel.SetDock(mark, Dock.Left);
        body.Children.Add(mark);
        body.Children.Add(text);

        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(body);
        Content = root;
        Loaded += (_, _) =>
        {
            OkButton.Focus();
            Shown(null, this);
        };
    }

    /// <summary>表示された（テストで押すため）。</summary>
    internal static event EventHandler<ErrorWindow> Shown = (_, _) => { };

    /// <summary>文（テスト用）</summary>
    internal TextBlock MessageText { get; }

    /// <summary>「詳しい内容」（テスト用）</summary>
    internal Expander DetailExpander { get; }

    /// <summary>詳しい内容の文（テスト用）</summary>
    internal TextBox DetailText { get; }

    /// <summary>「詳しい内容をコピー」（テスト用）</summary>
    internal Button CopyButton { get; }

    /// <summary>「OK」（テスト用）</summary>
    internal Button OkButton { get; }

    // クリップボードがほかのアプリに使われていてコピーできないときは何もしない（文は欄から選んでコピーできる）
    private static void Copy(string detail)
    {
        try
        {
            Clipboard.SetText(detail);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
        }
    }
}
