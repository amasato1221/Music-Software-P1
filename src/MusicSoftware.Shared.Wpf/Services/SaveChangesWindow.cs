using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Shared.Wpf.Services;

/// <summary>
/// 保存していない変更の確認（「保存する／保存しない／キャンセル」）。項目を渡すと、チェックで保存するものを選ぶ一覧付きになる
/// （終了時に複数のモードに未保存があるとき）。既定のボタンは「保存する」、Esc（キャンセルのボタン）・×はキャンセル。
/// 標準の MessageBox はボタンの文字を変えられないため自前で持つ。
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
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel { Margin = new Thickness(16) };
        bool many = items is not null;
        SaveButton = NewButton(many ? "保存して閉じる" : "保存する", SaveChoice.Save);
        SaveButton.IsDefault = true;
        DontSaveButton = NewButton(many ? "保存せずに閉じる" : "保存しない", SaveChoice.DontSave);
        CancelButton = NewButton("キャンセル", SaveChoice.Cancel);
        CancelButton.IsCancel = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(SaveButton);
        buttons.Children.Add(DontSaveButton);
        buttons.Children.Add(CancelButton);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);

        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        foreach (string item in items ?? Array.Empty<string>())
        {
            var check = new CheckBox { Content = item, IsChecked = true, Margin = new Thickness(8, 8, 0, 0) };
            check.Checked += (_, _) => UpdateSaveEnabled();
            check.Unchecked += (_, _) => UpdateSaveEnabled();
            _checks.Add(check);
            body.Children.Add(check);
        }

        root.Children.Add(body);
        Content = root;
        Loaded += (_, _) =>
        {
            SaveButton.Focus();
            Shown(null, this);
        };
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

    /// <summary>表示された（テストで押すため）。</summary>
    internal static event EventHandler<SaveChangesWindow> Shown = (_, _) => { };

    // 一覧があるときは、1つもチェックしていなければ「保存して閉じる」を押せなくする
    private void UpdateSaveEnabled() => SaveButton.IsEnabled = _checks.Any(c => c.IsChecked == true);

    private Button NewButton(string text, SaveChoice choice)
    {
        var button = new Button { Content = text, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 4, 12, 4) };
        button.Click += (_, _) => Answer(choice);
        return button;
    }

    private void Answer(SaveChoice choice)
    {
        Choice = choice;
        Close();
    }
}
