using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using MusicSoftware.App.Avalonia;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Feedback;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Settings;
using MusicSoftware.Shared.Avalonia.Modes;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>モードを指定してシェルとメイン画面を作る（画面のスレッドで使う）。</summary>
internal sealed class ShellFixture : IDisposable
{
    public ShellFixture(IReadOnlyList<IModeViewFactory>? modes = null, OsKind os = OsKind.Windows, IFeedbackSender? feedback = null, Action<TestRig>? prepare = null, bool show = true)
    {
        prepare?.Invoke(Rig);
        Host = AppHost.Start(Rig.Options(new AvaloniaUiDispatcher(global::Avalonia.Threading.Dispatcher.UIThread), modes is null ? null : (_, _) => modes, feedback));
        Window = new MainWindow(Host.Shell, Host.Factories, Host.Services, Rig.Settings, os);
        if (show)
        {
            Window.Show();
            Ui.Flush();
            WaitForBrowserScan();
        }
    }

    /// <summary>
    /// 素材ブラウザの最初の一覧作り（別スレッド）が終わるまで待つ。
    /// 終わったときの「素材を N 件見つけました」が、テストで確かめるステータス表示を後から上書きしないようにする。
    /// </summary>
    private void WaitForBrowserScan()
    {
        var browser = Shell.Modes.OfType<MusicSoftware.Browser.BrowserModeModule>().FirstOrDefault();
        DateTime limit = DateTime.UtcNow.AddSeconds(30);
        while (browser is not null && browser.BrowserViewModel.IsScanning && DateTime.UtcNow < limit)
        {
            Thread.Sleep(10);
            Ui.Flush();
        }
    }

    public TestRig Rig { get; } = new();

    public AppHost Host { get; }

    public MainWindow Window { get; }

    public Core.ViewModels.ShellViewModel Shell => Host.Shell;

    /// <summary>標準の 7 モード（準備中）と、テスト用のモードを足した一覧。</summary>
    public static IReadOnlyList<IModeViewFactory> With(params IModeModule[] extra) =>
        extra.Select(m => (IModeViewFactory)new TestFactory(m)).Concat(new[] { (IModeViewFactory)new TestFactory(new PreparingPanelModule(new PlaceholderModeModule("browser", "素材ブラウザ", string.Empty, 70), DockPanelSide.Left, 320)) }).ToList();

    /// <summary>開いているダイアログ（最後に開いたもの）。</summary>
    public T Dialog<T>()
        where T : Window
    {
        Ui.Flush();
        return Window.OwnedWindows.OfType<T>().Last();
    }

    /// <summary>ボタンを名前か表示で探して押す。</summary>
    public static void Click(Window window, string text)
    {
        Button button = window.GetLogicalDescendants().OfType<Button>().First(b => b.Name == text || Equals(b.Content, text));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();
    }

    /// <summary>メニューの項目を表示で探す。</summary>
    public static MenuItem Item(ItemsControl parent, string header) =>
        parent.Items.OfType<MenuItem>().First(m => m.Header as string == header);

    /// <summary>メニューの項目を押す（Click と Command）。</summary>
    public static void Press(MenuItem item)
    {
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (item.Command?.CanExecute(item.CommandParameter) == true)
        {
            item.Command.Execute(item.CommandParameter);
        }

        Ui.Flush();
    }

    public void Dispose()
    {
        foreach (Window owned in Window.OwnedWindows.ToList())
        {
            owned.Close();
        }

        Window.Close();
        Ui.Flush();
        Host.Dispose();
    }
}

/// <summary>モードの画面を作る（テスト用）。</summary>
internal sealed class TestFactory : IModeViewFactory
{
    private readonly Func<Control> _create;

    public TestFactory(IModeModule module, Func<Control>? create = null)
    {
        Module = module;
        _create = create ?? (() => new TextBox { Text = module.Id });
    }

    public IModeModule Module { get; }

    public Control CreateView() => _create();
}

/// <summary>キーを覚えるモード（元に戻す・全画面・閉じる前の確認を持つ）。</summary>
internal sealed class TestModule : PlainModule, IUndoableMode, IFullScreenMode
{
    private bool _isFullScreen;

    public TestModule(string id, int order)
        : base(id, order)
    {
    }

    public event EventHandler? FullScreenChanged;

    public List<KeyInput> Keys { get; } = new();

    public UndoHistory History { get; } = new();

    public bool IsFullScreen
    {
        get => _isFullScreen;
        set
        {
            _isFullScreen = value;
            FullScreenChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>閉じる前の確認（null は閉じてよい）</summary>
    public Func<Task<bool>>? CloseCheck { get; set; }

    public override bool HandleKey(KeyInput key)
    {
        Keys.Add(key);
        return true;
    }

    public override Task<bool> CanCloseAsync() => CloseCheck?.Invoke() ?? Task.FromResult(true);

    public void ExitFullScreen() => IsFullScreen = false;

    /// <summary>操作を 1 つ記録する。</summary>
    public void Do(string name) => History.Execute(new Edit(name));

    private sealed class Edit : IEditCommand
    {
        public Edit(string name) => Name = name;

        public string Name { get; }

        public void Execute()
        {
        }

        public void Undo()
        {
        }
    }
}
