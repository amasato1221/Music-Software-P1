using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Threading;

// Avalonia の画面のスレッドはテスト全体で一つなので、テストクラスを並行して動かさない
// （並行させると、画面のスレッドの準備が別のスレッドと重なり Windows の CI で失敗する）
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>テスト用のアプリ（共通の配色を読み込む）。</summary>
public sealed class TestApp : Application
{
    /// <inheritdoc />
    public override void Initialize()
    {
        // 本物のアプリと同じく暗い配色（DarkTheme.axaml の Dark の色）を使う
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new StyleInclude(new Uri("avares://MusicSoftware.Sequencer.Avalonia.Tests/"))
        {
            Source = new Uri("avares://MusicSoftware.Shared.Avalonia/Theme/DarkTheme.axaml"),
        });
    }

    /// <summary>ヘッドレスで、Skia で実際に描く設定にする。</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>画面のスレッドでテストを動かす（画面の処理は 1 回の Run で終える）。</summary>
public static class Ui
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    /// <summary>画面のスレッドで実行して終わるまで待つ。</summary>
    public static void Run(Action action) => Session.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();
}

/// <summary>部品を 1 つ置いたウィンドウを出し、描く・マウスで操作する。</summary>
public sealed class TestWindow : IDisposable
{
    /// <summary>作成して表示する（部品は左上に置く）。</summary>
    public TestWindow(Control content, double width = 600, double height = 400)
    {
        Window = new Window { Width = width, Height = height, Content = content };
        Window.Show();
        Flush();
    }

    /// <summary>ウィンドウ</summary>
    public Window Window { get; }

    /// <summary>たまった画面の処理を進める。</summary>
    public static void Flush() => Dispatcher.UIThread.RunJobs();

    /// <summary>今の画面を描く（Render を通す）。</summary>
    public void Render()
    {
        Flush();
        Assert.NotNull(Window.CaptureRenderedFrame());
    }

    /// <summary>押す。</summary>
    public void Down(double x, double y, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.MouseDown(new Point(x, y), button, modifiers);
        Flush();
    }

    /// <summary>動かす。</summary>
    public void Move(double x, double y, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.MouseMove(new Point(x, y), modifiers);
        Flush();
    }

    /// <summary>離す。</summary>
    public void Up(double x, double y, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.MouseUp(new Point(x, y), button, modifiers);
        Flush();
    }

    /// <summary>ホイールを回す。</summary>
    public void Wheel(double x, double y, double deltaX, double deltaY, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.MouseWheel(new Point(x, y), new Vector(deltaX, deltaY), modifiers);
        Flush();
    }

    /// <inheritdoc />
    public void Dispose() => Window.Close();
}
