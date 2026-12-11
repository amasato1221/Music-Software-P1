using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Shared.Avalonia.Services;

/// <summary>
/// 保存していない変更の確認（「保存する／保存しない／キャンセル」。WPF 版の SaveChangesWindow と同じ）。
/// 項目を渡すと、チェックで保存するものを選ぶ一覧付きになる（終了時に複数のモードに未保存があるとき）。
/// 既定のボタンは「保存する」、Esc（キャンセルのボタン）・×はキャンセル。
/// </summary>
public sealed class SaveChangesWindow : Window
{
    private readonly List<CheckBox> _checks = new();

    /// <summary>作成する。</summary>
    /// <param name="title">タイトル</param>
    /// <param name="message">メッセージ</param>
    /// <param name="items">保存していないものの一覧。null なら一覧なし（1つだけの確認）</param>
    public SaveChangesWindow(string title, string message, IReadOnlyList<string>? items)
    {
        Title = title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        bool many = items is not null;
        SaveButton = NewButton(many ? "保存して閉じる" : "保存する", SaveChoice.Save);
        SaveButton.IsDefault = true;
        DontSaveButton = NewButton(many ? "保存せずに閉じる" : "保存しない", SaveChoice.DontSave);
        CancelButton = NewButton("キャンセル", SaveChoice.Cancel);
        CancelButton.IsCancel = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(SaveButton);
        buttons.Children.Add(DontSaveButton);
        buttons.Children.Add(CancelButton);

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock { Text = message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap });
        foreach (string item in items ?? Array.Empty<string>())
        {
            var check = new CheckBox { Content = item, IsChecked = true, Margin = new Thickness(8, 0, 0, 0) };
            check.IsCheckedChanged += (_, _) => SaveButton.IsEnabled = _checks.Any(c => c.IsChecked == true);
            _checks.Add(check);
            body.Children.Add(check);
        }

        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(body);
        Content = root;
    }

    /// <summary>押されたボタン（閉じるボタン・Esc はキャンセル）</summary>
    public SaveChoice Choice { get; private set; } = SaveChoice.Cancel;

    /// <summary>チェックが付いている項目の番号</summary>
    public IReadOnlyList<int> CheckedItems =>
        Enumerable.Range(0, _checks.Count).Where(i => _checks[i].IsChecked == true).ToList();

    /// <summary>「保存する」（テスト用）</summary>
    internal Button SaveButton { get; }

    /// <summary>「保存しない」（テスト用）</summary>
    internal Button DontSaveButton { get; }

    /// <summary>「キャンセル」（テスト用）</summary>
    internal Button CancelButton { get; }

    /// <summary>一覧のチェック（テスト用）</summary>
    internal IReadOnlyList<CheckBox> Checks => _checks;

    /// <summary><see cref="ShowAsync"/> で出した確認が表示された（テストで押すため）。</summary>
    internal static event EventHandler<SaveChangesWindow> Shown = (_, _) => { };

    /// <summary>確認を出して閉じるまで待ち、閉じた画面を返す（答えは <see cref="Choice"/>）。親がなければ単独のウィンドウとして出す。</summary>
    public static async Task<SaveChangesWindow> ShowAsync(Window? owner, string title, string message, IReadOnlyList<string>? items)
    {
        var window = new SaveChangesWindow(title, message, items);
        window.Opened += (_, _) => Shown(null, window);
        if (owner is not null && owner.IsVisible)
        {
            await window.ShowDialog(owner);
            return window;
        }

        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show();
        await closed.Task;
        return window;
    }

    private Button NewButton(string text, SaveChoice choice)
    {
        var button = new Button { Content = text, MinWidth = 96 };
        button.Click += (_, _) => Answer(choice);
        return button;
    }

    private void Answer(SaveChoice choice)
    {
        Choice = choice;
        Close();
    }
}
