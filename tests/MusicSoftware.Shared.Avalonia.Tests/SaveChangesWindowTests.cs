using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MusicSoftware.Core.Services;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>
/// 保存していない変更の確認（3択・一覧）の画面（Issue #111）。
/// ボタンごとの答え、一覧のチェック、Esc・×はキャンセル、親がないときの単独表示を確かめる。
/// </summary>
[Collection("MessageWindow")]
public class SaveChangesWindowTests
{
    [Fact]
    public void 一つだけの確認_ボタンの文字と既定のボタン() => Ui.Run(() =>
    {
        var w = new SaveChangesWindow("シーケンサー", "保存しますか？", null);
        Assert.Equal("保存する", w.SaveButton.Content);
        Assert.Equal("保存しない", w.DontSaveButton.Content);
        Assert.Equal("キャンセル", w.CancelButton.Content);
        Assert.True(w.SaveButton.IsDefault);
        Assert.True(w.CancelButton.IsCancel);
        Assert.Empty(w.Checks);
        Assert.Empty(w.CheckedItems);
        Assert.Equal(SaveChoice.Cancel, w.Choice); // まだ押していなければキャンセル扱い
    });

    [Fact]
    public void 一覧の確認_ボタンの文字_初めは全部チェック_全部外すと保存できない() => Ui.Run(() =>
    {
        var w = new SaveChangesWindow("保存していない変更", "選んでください", new[] { "a", "b" });
        Assert.Equal("保存して閉じる", w.SaveButton.Content);
        Assert.Equal("保存せずに閉じる", w.DontSaveButton.Content);
        Assert.Equal(new[] { 0, 1 }, w.CheckedItems);
        w.Checks[0].IsChecked = false;
        Assert.Equal(new[] { 1 }, w.CheckedItems);
        Assert.True(w.SaveButton.IsEnabled);
        w.Checks[1].IsChecked = false;
        Assert.False(w.SaveButton.IsEnabled);
        w.Checks[1].IsChecked = true;
        Assert.True(w.SaveButton.IsEnabled);
    });

    /// <summary>押したボタンがそのまま答えになる。</summary>
    [Theory]
    [InlineData(0, SaveChoice.Save)]
    [InlineData(1, SaveChoice.DontSave)]
    [InlineData(2, SaveChoice.Cancel)]
    public void 三択_押したボタンが答え(int button, SaveChoice expected) => Ui.Run(() =>
    {
        using var owner = new TestWindow(new Border());
        var dialogs = new AvaloniaDialogService(() => owner.Window);
        using var _ = Answer(w => Click(button switch { 0 => w.SaveButton, 1 => w.DontSaveButton, _ => w.CancelButton }));
        Assert.Equal(expected, dialogs.AskSave("シーケンサー", "保存しますか？"));
    });

    [Fact]
    public void 三択_Escと閉じるボタンはキャンセル() => Ui.Run(() =>
    {
        using var owner = new TestWindow(new Border());
        var dialogs = new AvaloniaDialogService(() => owner.Window);
        using (Answer(w => w.KeyPressEscape()))
        {
            Assert.Equal(SaveChoice.Cancel, dialogs.AskSave("t", "m"));
        }

        using (Answer(w => w.Close()))
        {
            Assert.Equal(SaveChoice.Cancel, dialogs.AskSave("t", "m"));
        }
    });

    [Fact]
    public void 一覧_選んだものを保存_保存しない_キャンセル() => Ui.Run(() =>
    {
        using var owner = new TestWindow(new Border());
        var dialogs = new AvaloniaDialogService(() => owner.Window);
        string[] items = { "シーケンサー：無題", "サンプラー：ドラム" };
        using (Answer(w =>
        {
            w.Checks[0].IsChecked = false;
            Click(w.SaveButton);
        }))
        {
            Assert.Equal(new[] { 1 }, dialogs.AskSaveMany("t", "m", items));
        }

        using (Answer(w => Click(w.DontSaveButton)))
        {
            Assert.Empty(dialogs.AskSaveMany("t", "m", items)!);
        }

        using (Answer(w => w.KeyPressEscape()))
        {
            Assert.Null(dialogs.AskSaveMany("t", "m", items));
        }

        Assert.Throws<ArgumentNullException>(() => dialogs.AskSaveMany("t", "m", null!));
    });

    [Fact]
    public void 親がないときと隠れているときは単独のウィンドウで出す() => Ui.Run(() =>
    {
        var dialogs = new AvaloniaDialogService(() => null);
        using (Answer(w =>
        {
            Assert.Null(w.Owner);
            Click(w.DontSaveButton);
        }))
        {
            Assert.Equal(SaveChoice.DontSave, dialogs.AskSave("t", "m"));
        }

        var hidden = new Window();
        var hiddenDialogs = new AvaloniaDialogService(() => hidden);
        using (Answer(w =>
        {
            Assert.Null(w.Owner);
            Click(w.SaveButton);
        }))
        {
            Assert.Equal(SaveChoice.Save, hiddenDialogs.AskSave("t", "m"));
        }
    });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    // 確認が出たら操作する（入れ子の処理ループの中で呼ばれる）
    private static IDisposable Answer(Action<SaveChangesWindow> action)
    {
        EventHandler<SaveChangesWindow> handler = (_, w) => Dispatcher.UIThread.Post(() => action(w));
        SaveChangesWindow.Shown += handler;
        return new Unsubscribe(() => SaveChangesWindow.Shown -= handler);
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
