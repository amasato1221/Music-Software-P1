using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
    public MessageWindow(string title, string message, MessageKind kind)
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
        body.Children.Add(text);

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
    public static async Task<bool> ShowAsync(Window? owner, string title, string message, MessageKind kind)
    {
        var window = new MessageWindow(title, message, kind);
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

    private static IBrush BrushOf(MessageKind kind) => kind switch
    {
        MessageKind.Warning => ThemeBrushes.Warning,
        MessageKind.Error => ThemeBrushes.Error,
        _ => ThemeBrushes.Accent,
    };
}
