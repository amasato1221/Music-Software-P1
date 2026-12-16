using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MusicSoftware.Core.Services;
using MusicSoftware.Shared.Wpf.Services;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>
/// 失敗のエラー表示（原因・対処と、開いたときだけ見える詳しい内容、Issue #162）。WPF の窓なので Windows の CI でだけ動く。
/// 判定「親が表示中か」の真・偽と、コピー・OK を確かめる。
/// </summary>
[Collection("SaveChangesWindow")]
public class ErrorWindowTests
{
    [Fact]
    public void 文と詳しい内容_初めは閉じている() => Sta.Run(() =>
    {
        var w = new ErrorWindow("録音", "録音を開始できませんでした。\n\n原因：…", "System.IO.IOException: disk full");
        Assert.Equal("録音", w.Title);
        Assert.Equal("録音を開始できませんでした。\n\n原因：…", w.MessageText.Text);
        Assert.Equal("詳しい内容", w.DetailExpander.Header);
        Assert.False(w.DetailExpander.IsExpanded);
        Assert.Equal("System.IO.IOException: disk full", w.DetailText.Text);
        Assert.True(w.DetailText.IsReadOnly);
        Assert.True(w.OkButton.IsDefault);
        Assert.True(w.OkButton.IsCancel);
        Click(w.CopyButton);   // クリップボードが使えなくても例外にならない
        w.Close();
    });

    [Fact]
    public void 失敗の表示_原因と対処を出し_親が表示中なら親を付ける() => Sta.Run(() =>
    {
        var owner = new Window { Width = 200, Height = 150, ShowActivated = false };
        var dialogs = new WpfDialogService(() => owner);
        var error = new FileNotFoundException("Could not find file 'a.wav'.");
        string? shown = null;
        string? detail = null;
        using (Show(w =>
        {
            Assert.Null(w.Owner);   // 親が隠れているときは付けない
            shown = w.MessageText.Text;
            detail = w.DetailText.Text;
            Click(w.OkButton);
        }))
        {
            dialogs.ShowError("開く", "開けませんでした。", error);
        }

        Assert.Equal(FailureExplainer.Compose("開けませんでした。", error), shown);
        Assert.Equal(FailureExplainer.TechnicalDetail(error), detail);

        owner.Show();
        using (Show(w =>
        {
            Assert.Same(owner, w.Owner);
            Click(w.OkButton);
        }))
        {
            dialogs.ShowError("開く", "開けませんでした。", error);
        }

        owner.Close();
        Assert.Throws<ArgumentNullException>(() => dialogs.ShowError("開く", "開けませんでした。", null!));
    });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    // 表示されたら操作する（ShowDialog の処理ループの中で呼ばれる）
    private static IDisposable Show(Action<ErrorWindow> action)
    {
        EventHandler<ErrorWindow> handler = (_, w) => w.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => action(w)));
        ErrorWindow.Shown += handler;
        return new Unsubscribe(() => ErrorWindow.Shown -= handler);
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
