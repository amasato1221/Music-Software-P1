using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Services;

/// <summary>メッセージの種類（ボタンと印が変わる）。</summary>
public enum MessageKind
{
    /// <summary>お知らせ（OK だけ）</summary>
    Information,

    /// <summary>注意（OK だけ）</summary>
    Warning,

    /// <summary>エラー（OK だけ）</summary>
    Error,

    /// <summary>はい／いいえの確認</summary>
    Question,
}

/// <summary>
/// メッセージボックス（WPF の MessageBox の代わり）。Avalonia には標準のメッセージボックスがないため自前で持つ。
/// 結果は「はい」「OK」なら true。閉じるボタンや Esc は false（いいえ）。
/// </summary>
public sealed class MessageWindow : Window
{
    private readonly Button _primary;
    private bool _result;

    /// <summary>作成する。</summary>
    /// <param name="title">タイトル</param>
    /// <param name="message">文</param>
    /// <param name="kind">種類</param>
    /// <param name="detail">開いたときだけ見せる「詳しい内容」（失敗の英語の元の文など、Issue #162）。null なら出さない</param>
    public MessageWindow(string title, string message, MessageKind kind, string? detail = null)
    {
        Title = title;
        Kind = kind;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        var mark = new TextBlock
        {
            Text = MarkOf(kind),
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            Foreground = BrushOf(kind),
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        var body = new DockPanel();
        DockPanel.SetDock(mark, Dock.Left);
        body.Children.Add(mark);
        if (detail is null)
        {
            body.Children.Add(text);
        }
        else
        {
            var column = new StackPanel();
            column.Children.Add(text);
            column.Children.Add(BuildDetail(detail));
            body.Children.Add(column);
        }

        _primary = new Button { Content = kind == MessageKind.Question ? "はい" : "OK", IsDefault = true, MinWidth = 80 };
        _primary.Click += (_, _) => Close(true);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(_primary);
        if (kind == MessageKind.Question)
        {
            var no = new Button { Content = "いいえ", IsCancel = true, MinWidth = 80 };
            no.Click += (_, _) => Close(false);
            buttons.Children.Add(no);
        }

        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(body);
        Content = root;
    }

    /// <summary>種類</summary>
    public MessageKind Kind { get; }

    /// <summary><see cref="ShowAsync"/> で出したメッセージが表示された（テストで押すため）。</summary>
    internal static event EventHandler<MessageWindow> Shown = (_, _) => { };

    /// <summary>「はい」「OK」のボタン（テスト用）</summary>
    internal Button PrimaryButton => _primary;

    /// <summary>「詳しい内容」（なければ null。テスト用）</summary>
    internal Expander? DetailExpander { get; private set; }

    /// <summary>詳しい内容の文（なければ null。テスト用）</summary>
    internal TextBox? DetailText { get; private set; }

    /// <summary>「詳しい内容をコピー」（なければ null。テスト用）</summary>
    internal Button? CopyButton { get; private set; }

    /// <summary>種類ごとの印</summary>
    public static string MarkOf(MessageKind kind) => kind switch
    {
        MessageKind.Warning => "!",
        MessageKind.Error => "×",
        MessageKind.Question => "?",
        _ => "i",
    };

    /// <summary>
    /// メッセージを出して閉じるまで待つ。親がなければ単独のウィンドウとして出す。
    /// 「はい」「OK」なら true。
    /// </summary>
    public static async Task<bool> ShowAsync(Window? owner, string title, string message, MessageKind kind, string? detail = null)
    {
        var window = new MessageWindow(title, message, kind, detail);
        window.Opened += (_, _) => Shown(null, window);
        if (owner is not null && owner.IsVisible)
        {
            return await window.ShowDialog<bool?>(owner) == true;
        }

        var closed = new TaskCompletionSource<bool>();
        window.Closed += (_, _) => closed.TrySetResult(window._result);
        window.Show();
        return await closed.Task;
    }

    // 結果を覚えてから閉じる（親のない単独表示でも結果を返せるように）
    private void Close(bool result)
    {
        _result = result;
        base.Close(result);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Esc は「いいえ」。キャンセルのボタンがないお知らせでも閉じられるようにする
        if (e.Key == Key.Escape)
        {
            Close(false);
            e.Handled = true;
        }
    }

    // 開け閉めできる「詳しい内容」：選んでコピーできる文の欄と、まとめてコピーするボタン
    private Expander BuildDetail(string detail)
    {
        DetailText = new TextBox
        {
            Text = detail,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 160,
            FontFamily = new FontFamily("Menlo, Consolas, monospace"),
        };
        CopyButton = new Button { Content = "詳しい内容をコピー", Margin = new Thickness(0, 6, 0, 0), Classes = { "small" } };
        CopyButton.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(detail);
            }
        };
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(DetailText);
        panel.Children.Add(CopyButton);
        DetailExpander = new Expander { Header = "詳しい内容", Content = panel, IsExpanded = false, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        return DetailExpander;
    }

    private static IBrush BrushOf(MessageKind kind) => kind switch
    {
        MessageKind.Warning => ThemeBrushes.Warning,
        MessageKind.Error => ThemeBrushes.Error,
        _ => ThemeBrushes.Accent,
    };
}
