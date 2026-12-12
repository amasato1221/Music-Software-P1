using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MusicSoftware.Core.Services;
using MusicSoftware.Shared.Wpf.Services;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>
/// 保存していない変更の確認（3択・一覧）の画面（Issue #111）。WPF の窓なので Windows の CI でだけ動く。
/// ボタンごとの答え、一覧のチェック、×はキャンセル、親が隠れているときの出し方を確かめる。
/// </summary>
[Collection("SaveChangesWindow")]
public class SaveChangesWindowTests
{
    [Fact]
    public void 一つだけの確認_ボタンの文字と既定のボタン() => Sta.Run(() =>
    {
        var w = new SaveChangesWindow("シーケンサー", "保存しますか？", null);
        Assert.Equal("保存する", w.SaveButton.Content);
        Assert.Equal("保存しない", w.DontSaveButton.Content);
        Assert.Equal("キャンセル", w.CancelButton.Content);
        Assert.True(w.SaveButton.IsDefault);
        Assert.True(w.CancelButton.IsCancel);
        Assert.Empty(w.Checks);
        Assert.Equal(SaveChoice.Cancel, w.Choice);
        w.Close();
    });

    [Fact]
    public void 一覧の確認_初めは全部チェック_全部外すと保存できない() => Sta.Run(() =>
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
        w.Close();
    });

    [Theory]
    [InlineData(0, SaveChoice.Save)]
    [InlineData(1, SaveChoice.DontSave)]
    [InlineData(2, SaveChoice.Cancel)]
    [InlineData(3, SaveChoice.Cancel)] // ×で閉じた
    public void 三択_押したボタンが答え(int button, SaveChoice expected) => Sta.Run(() =>
    {
        var dialogs = new WpfDialogService(() => null);
        using var _ = Answer(w =>
        {
            if (button == 3)
            {
                w.Close();
            }
            else
            {
                Click(button switch { 0 => w.SaveButton, 1 => w.DontSaveButton, _ => w.CancelButton });
            }
        });
        Assert.Equal(expected, dialogs.AskSave("シーケンサー", "保存しますか？"));
    });

    [Fact]
    public void 一覧_選んだものを保存_保存しない_キャンセル() => Sta.Run(() =>
    {
        var dialogs = new WpfDialogService(() => null);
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

        using (Answer(w => Click(w.CancelButton)))
        {
            Assert.Null(dialogs.AskSaveMany("t", "m", items));
        }

        Assert.Throws<ArgumentNullException>(() => dialogs.AskSaveMany("t", "m", null!));
    });

    /// <summary>親の判定「親がある かつ 表示中」（真のときだけ親にする）。</summary>
    [Fact]
    public void 親が表示中なら親にする_隠れていれば単独で出す() => Sta.Run(() =>
    {
        var owner = new Window { Width = 200, Height = 150, ShowActivated = false };
        var dialogs = new WpfDialogService(() => owner);
        using (Answer(w =>
        {
            Assert.Null(w.Owner);
            Click(w.SaveButton);
        }))
        {
            Assert.Equal(SaveChoice.Save, dialogs.AskSave("t", "m"));
        }

        owner.Show();
        using (Answer(w =>
        {
            Assert.Same(owner, w.Owner);
            Click(w.DontSaveButton);
        }))
        {
            Assert.Equal(SaveChoice.DontSave, dialogs.AskSave("t", "m"));
        }

        owner.Close();
    });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    // 確認が出たら操作する（ShowDialog の処理ループの中で呼ばれる）
    private static IDisposable Answer(Action<SaveChangesWindow> action)
    {
        EventHandler<SaveChangesWindow> handler = (_, w) => w.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => action(w)));
        SaveChangesWindow.Shown += handler;
        return new Unsubscribe(() => SaveChangesWindow.Shown -= handler);
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
