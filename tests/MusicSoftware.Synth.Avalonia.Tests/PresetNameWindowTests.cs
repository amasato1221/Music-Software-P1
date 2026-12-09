using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MusicSoftware.Synth.Avalonia.Views;

namespace MusicSoftware.Synth.Avalonia.Tests;

/// <summary>プリセット名の入力画面（D-03）のテスト。番号はテスト仕様書 5章の表。</summary>
public sealed class PresetNameWindowTests
{
    /// <summary>次に入力画面が開いたとき、1回だけ処理を行う。</summary>
    internal static void WhenOpened(Action<PresetNameWindow> action)
    {
        EventHandler? handler = null;
        handler = (sender, _) =>
        {
            PresetNameWindow.AnyOpened -= handler;
            var dialog = (PresetNameWindow)sender!;
            Dispatcher.UIThread.Post(() => action(dialog));
        };
        PresetNameWindow.AnyOpened += handler;
    }

    /// <summary>閉じた後の処理（モーダルの終わりの通知）が済むまで画面の処理を進める。</summary>
    internal static void WaitFor(Task task)
    {
        for (int i = 0; i < 100 && !task.IsCompleted; i++)
        {
            TestWindow.Flush();
            Thread.Sleep(1);
        }

        Assert.True(task.IsCompleted);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public void SA15_表示_初めの名前を入れて全部選んだ状態で開く() => Ui.Run(() =>
    {
        var dialog = new PresetNameWindow("初めの名前");
        Assert.Equal("プリセットの保存", dialog.Title);
        Assert.Equal(PresetNameWindow.MaxNameLength, dialog.NameBox.MaxLength);
        Assert.Equal("初めの名前", dialog.EnteredName);
        Assert.Null(dialog.Result);
        dialog.Show();
        TestWindow.Flush();
        Assert.Equal(0, dialog.NameBox.SelectionStart);
        Assert.Equal("初めの名前".Length, dialog.NameBox.SelectionEnd);
        Assert.NotNull(dialog.CaptureRenderedFrame());
        dialog.NameBox.Text = null;
        Assert.Equal(string.Empty, dialog.EnteredName);
        dialog.Close();
    });

    // 判定 owner is not null（親あり＝モーダル／親なし）× 結果（OK／キャンセル）
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void SA16_ShowAsync_親の有無とOK_キャンセル(bool withOwner, bool ok) => Ui.Run(() =>
    {
        using var owner = withOwner ? new TestWindow(new Panel(), 400, 300) : null;
        var dialog = new PresetNameWindow("名前");
        Task<string?> task = dialog.ShowAsync(owner?.Window);
        TestWindow.Flush();
        Assert.True(dialog.IsVisible);
        dialog.NameBox.Text = "新しい名前";
        Click(ok ? dialog.OkButton : dialog.CancelButton);
        WaitFor(task);
        Assert.Equal(ok ? "新しい名前" : null, task.Result);
    });

    // 判定 e.Key == Escape（先に処理された Handled のキーは届かない）
    [Fact]
    public void SA17_キー_Escで閉じてnull_ほかのキーでは閉じない() => Ui.Run(() =>
    {
        var dialog = new PresetNameWindow("名前");
        Task<string?> task = dialog.ShowAsync(null);
        TestWindow.Flush();

        dialog.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.None); // Esc 以外
        TestWindow.Flush();
        Assert.False(task.IsCompleted);

        // 入力欄が先に処理した（Handled）Esc では閉じない
        var handled = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Handled = true };
        dialog.RaiseEvent(handled);
        TestWindow.Flush();
        Assert.False(task.IsCompleted);

        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        WaitFor(task);
        Assert.Null(task.Result);
    });

    [Fact]
    public void SA18_閉じるボタン相当_OKを押さずに閉じたらnull() => Ui.Run(() =>
    {
        var dialog = new PresetNameWindow("名前");
        Task<string?> task = dialog.ShowAsync(null);
        TestWindow.Flush();
        dialog.Close();
        WaitFor(task);
        Assert.Null(task.Result);
    });

    [Fact]
    public void SA19_Ask_閉じるまで待って結果を返す() => Ui.Run(() =>
    {
        WhenOpened(d =>
        {
            d.NameBox.Text = "待って返す";
            Click(d.OkButton);
        });
        Assert.Equal("待って返す", PresetNameWindow.Ask(null, "初め"));

        WhenOpened(d => Click(d.CancelButton));
        Assert.Null(PresetNameWindow.Ask(null, "初め"));
    });
}
