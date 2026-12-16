using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>画面のスレッド・ダイアログのテスト。</summary>
[Collection("MessageWindow")]
public class ServicesTests
{
    [Fact]
    public void 画面のスレッドへ処理を頼む()
    {
        // ヘッドレスはテストの区切りごとに画面のスレッドを作り直すため、1 回の Ui.Run の中で確かめる
        (AvaloniaUiDispatcher dispatcher, bool access, int ran) = Ui.Run(() =>
        {
            var d = new AvaloniaUiDispatcher(Dispatcher.UIThread);
            int count = 0;
            d.Post(() => count++);
            Dispatcher.UIThread.RunJobs();
            return (d, d.CheckAccess(), count);
        });
        Assert.True(access);
        Assert.Equal(1, ran);
        Assert.False(dispatcher.CheckAccess()); // テストのスレッドは画面のスレッドではない
        Assert.Throws<ArgumentNullException>(() => dispatcher.Post(null!));
        Assert.NotNull(AvaloniaUiDispatcher.UIThread);
    }

    [Fact]
    public void 終了処理が始まったら頼まない()
    {
        int ran = Ui.Run(() =>
        {
            var dispatcher = new AvaloniaUiDispatcher(Dispatcher.UIThread);
            dispatcher.OnShutdownStarted();
            int count = 0;
            dispatcher.Post(() => count++);
            Dispatcher.UIThread.RunJobs();
            return count;
        });
        Assert.Equal(0, ran);
    }

    [Fact]
    public void Dispatcherなしでは作れない() =>
        Assert.Throws<ArgumentNullException>(() => new AvaloniaUiDispatcher(null!));

    [Fact]
    public void 絞り込みを分ける()
    {
        IReadOnlyList<FileDialogFilter> filters = FileDialogFilter.Parse("音声ファイル|*.mp3; *.wav|すべて|*.*|余り");
        Assert.Equal(2, filters.Count);
        Assert.Equal("音声ファイル", filters[0].Name);
        Assert.Equal(new[] { "*.mp3", "*.wav" }, filters[0].Patterns);
        Assert.Equal(new[] { "*.*" }, filters[1].Patterns);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("名前だけ")]
    [InlineData("空|;")]
    public void 絞り込みがないとき(string? filter) =>
        Assert.Empty(FileDialogFilter.Parse(filter));

    [Theory]
    [InlineData("WAV|*.wav", "wav")]
    [InlineData("すべて|*.*", null)]
    [InlineData("型|*", null)]
    [InlineData("型|*.", null)]
    [InlineData("型|abc.wav", null)]
    [InlineData("型|*.w*v", null)]
    [InlineData("", null)]
    public void 保存のときの拡張子(string filter, string? expected) =>
        Assert.Equal(expected, FileDialogFilter.DefaultExtension(FileDialogFilter.Parse(filter)));

    [Fact]
    public void 終わっている処理はすぐ返す() =>
        Assert.Equal(3, Ui.Run(() => ModalRunner.Run(() => Task.FromResult(3))));

    [Fact]
    public void 終わるまで画面の処理を回して待つ() => Ui.Run(() =>
    {
        var source = new TaskCompletionSource<int>();
        Dispatcher.UIThread.Post(() => source.SetResult(7));
        Assert.Equal(7, ModalRunner.Run(() => source.Task));
    });

    [Fact]
    public void 画面のスレッド以外から呼ぶと画面のスレッドで動かす()
    {
        bool onUi = false;
        int result = ModalRunner.Run(() =>
        {
            onUi = Dispatcher.UIThread.CheckAccess();
            return Task.FromResult(5);
        });
        Assert.Equal(5, result);
        Assert.True(onUi);
        Assert.Throws<ArgumentNullException>(() => ModalRunner.Run<int>(null!));
    }

    [Theory]
    [InlineData(MessageKind.Information, "i")]
    [InlineData(MessageKind.Warning, "!")]
    [InlineData(MessageKind.Error, "×")]
    [InlineData(MessageKind.Question, "?")]
    public void 種類ごとの印(MessageKind kind, string mark) => Assert.Equal(mark, MessageWindow.MarkOf(kind));

    [Fact]
    public void 確認ははいでtrue() => Ui.Run(() =>
    {
        using var owner = new TestWindow(new Border());
        var dialogs = new AvaloniaDialogService(() => owner.Window);
        using var _ = Answer(w => w.PrimaryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Assert.True(dialogs.Confirm("確認", "よいですか？"));
    });

    [Fact]
    public void 確認はいいえとEscでfalse() => Ui.Run(() =>
    {
        using var owner = new TestWindow(new Border());
        var dialogs = new AvaloniaDialogService(() => owner.Window);
        using (Answer(w => w.Close()))
        {
            Assert.False(dialogs.Confirm("確認", "よいですか？"));
        }

        using (Answer(w => w.KeyPressEscape()))
        {
            Assert.False(dialogs.Confirm("確認", "よいですか？"));
        }

        // お知らせ（キャンセルのボタンがない）でも Esc で閉じる。ほかのキーでは閉じない
        bool shown = ModalRunner.Run(() =>
        {
            using IDisposable answer = Answer(w =>
            {
                global::Avalonia.Headless.HeadlessWindowExtensions.KeyPress(w, Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
                Assert.True(w.IsVisible);
                w.KeyPressEscape();
            });
            return MessageWindow.ShowAsync(owner.Window, "お知らせ", "お知らせです", MessageKind.Information);
        });
        Assert.False(shown);

        using (Answer(w => ((Button)((StackPanel)((DockPanel)w.Content!).Children[0]).Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent))))
        {
            Assert.False(dialogs.Confirm("確認", "よいですか？"));
        }
    });

    [Fact]
    public void 親がないときと隠れているときは単独のウィンドウで出す() => Ui.Run(() =>
    {
        var dialogs = new AvaloniaDialogService(() => null);
        using (Answer(w =>
        {
            Assert.Equal(MessageKind.Error, w.Kind);
            Assert.Null(w.Owner);
            w.PrimaryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }))
        {
            dialogs.ShowError("エラー", "読めませんでした");
        }

        var hidden = new Window();
        Assert.False(ModalRunner.Run(() =>
        {
            using IDisposable answer = Answer(w => w.Close());
            return MessageWindow.ShowAsync(hidden, "注意", "注意です", MessageKind.Warning);
        }));
    });

    [Fact]
    public void 親がないときはファイル選択を出さない()
    {
        var dialogs = new AvaloniaDialogService(() => null);
        Assert.Empty(dialogs.OpenFiles("開く", "WAV|*.wav", true));
        Assert.Null(dialogs.SaveFile("保存", "WAV|*.wav", "a.wav"));
        Assert.Null(dialogs.PickFolder("フォルダ"));
        Assert.Throws<ArgumentNullException>(() => new AvaloniaDialogService(null!));
    }

    [Fact]
    public void 絞り込みと選んだ場所を変換する()
    {
        List<FilePickerFileType> types = AvaloniaDialogService.ToFileTypes("WAV|*.wav|すべて|*.*");
        Assert.Equal(new[] { "WAV", "すべて" }, types.Select(t => t.Name));
        Assert.Equal(new[] { "*.wav" }, types[0].Patterns!);

        Assert.Empty(AvaloniaDialogService.ToLocalPaths(null));
    }

    [Fact]
    public void 選べないときは何も返さない() => Ui.Run(() =>
    {
        // ヘッドレスのファイル選択は何も選ばない（実際の選択は Mac・Windows の手動テストで確かめる）
        using var owner = new TestWindow(new Border());
        var dialogs = new AvaloniaDialogService(() => owner.Window);
        Assert.Empty(dialogs.OpenFiles("開く", "WAV|*.wav", false));
        Assert.Null(dialogs.SaveFile("保存", "WAV|*.wav", "a.wav"));
        Assert.Null(dialogs.PickFolder("フォルダ"));
    });

    [Fact]
    public void 選んだファイルの場所を取り出す()
    {
        string path = Path.Combine(Path.GetTempPath(), "a.wav");
        Type type = typeof(IStorageItem).Assembly.GetType("Avalonia.Platform.Storage.FileIO.BclStorageFile")!;
        var file = (IStorageItem)Activator.CreateInstance(type, new FileInfo(path))!;
        Assert.Equal(path, AvaloniaDialogService.LocalPathOf(file));
        Assert.Null(AvaloniaDialogService.LocalPathOf(null));
        Assert.Equal(new[] { path }, AvaloniaDialogService.ToLocalPaths(new[] { file }));
    }

    [Fact]
    public void 場所の分からないものを除く()
    {
        Assert.Empty(AvaloniaDialogService.OnlyLocal(null));
        Assert.Equal(new[] { "/a.wav" }, AvaloniaDialogService.OnlyLocal(new[] { null, string.Empty, "/a.wav" }));
    }

    [Fact]
    public void 失敗のエラーは原因と対処を出し詳しい内容は閉じておきログに残す() => Ui.Run(() =>
    {
        using var owner = new TestWindow(new Border());
        var logger = new LinesLogger();
        var dialogs = new AvaloniaDialogService(() => owner.Window, logger);
        var error = new FileNotFoundException("Could not find file '/a.wav'.");
        global::Avalonia.Input.Platform.IClipboard? clipboard = null;
        using (Answer(w =>
        {
            Assert.Equal(MessageKind.Error, w.Kind);
            Assert.NotNull(w.DetailExpander);
            Assert.False(w.DetailExpander!.IsExpanded);
            Assert.Equal("詳しい内容", w.DetailExpander.Header);
            Assert.Equal("System.IO.FileNotFoundException: Could not find file '/a.wav'.", w.DetailText!.Text);
            Assert.True(w.DetailText.IsReadOnly);

            // コピーのボタンで詳しい内容をクリップボードへ（ヘッドレスにクリップボードがあれば中身も確かめる）
            w.CopyButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            clipboard = w.Clipboard;

            w.PrimaryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }))
        {
            dialogs.ShowError("読み込み", "読み込めませんでした。", error);
        }

        Assert.Equal(new[] { "W エラーを表示しました：読み込み：読み込めませんでした。" }, logger.Lines);
        Assert.Same(error, logger.Errors.Single());
        if (clipboard is not null)
        {
            string? copied = ModalRunner.Run(() => global::Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard));
            Assert.Equal("System.IO.FileNotFoundException: Could not find file '/a.wav'.", copied);
        }
    });

    [Fact]
    public void 失敗のエラーの文は原因と対処を足したもの() => Ui.Run(() =>
    {
        var window = new MessageWindow("読み込み", MusicSoftware.Core.Services.FailureExplainer.Compose("読み込めませんでした。", new UnauthorizedAccessException()), MessageKind.Error, "detail");
        string all = string.Join("\n", window.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("原因：その場所を読み書きする権限がありません", all);
        Assert.Contains("対処：", all);
        Assert.NotNull(window.CopyButton);
    });

    [Fact]
    public void 詳しい内容がなければ開け閉めの欄を出さない() => Ui.Run(() =>
    {
        var window = new MessageWindow("お知らせ", "お知らせです", MessageKind.Information);
        Assert.Null(window.DetailExpander);
        Assert.Null(window.DetailText);
        Assert.Null(window.CopyButton);
    });

    [Fact]
    public void ログを渡さなくても失敗のエラーを出せる() => Ui.Run(() =>
    {
        var dialogs = new AvaloniaDialogService(() => null);
        using (Answer(w =>
        {
            Assert.NotNull(w.DetailExpander);
            w.PrimaryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }))
        {
            dialogs.ShowError("エラー", "読めませんでした。", new InvalidOperationException("x"));
        }

        Assert.Throws<ArgumentNullException>(() => dialogs.ShowError("エラー", "読めませんでした。", null!));
    });

    /// <summary>ログの行と例外を残す偽物。</summary>
    private sealed class LinesLogger : MusicSoftware.Core.Logging.IAppLogger
    {
        public List<string> Lines { get; } = new();

        public List<Exception> Errors { get; } = new();

        public void Info(string message) => Lines.Add("I " + message);

        public void Warn(string message, Exception? ex = null) => Add("W " + message, ex);

        public void Error(string message, Exception? ex = null) => Add("E " + message, ex);

        private void Add(string line, Exception? ex)
        {
            Lines.Add(line);
            if (ex is not null)
            {
                Errors.Add(ex);
            }
        }
    }

    // メッセージが出たら操作する（入れ子の処理ループの中で呼ばれる）
    private static IDisposable Answer(Action<MessageWindow> action)
    {
        EventHandler<MessageWindow> handler = (_, w) => Dispatcher.UIThread.Post(() => action(w));
        MessageWindow.Shown += handler;
        return new Unsubscribe(() => MessageWindow.Shown -= handler);
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

}

/// <summary>テストでキーを押す。</summary>
internal static class WindowKeys
{
    public static void KeyPressEscape(this Window window)
    {
        global::Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
    }
}
