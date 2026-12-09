using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Xunit;

// Avalonia の画面のスレッドはテスト全体で一つなので、テストクラスを並行して動かさない
// （並行させると、画面のスレッドの準備が別のスレッドと重なり Windows の CI で失敗する）
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace MusicSoftware.Sampler.Avalonia.Tests;

/// <summary>テスト用のアプリ（共通の配色を読み込む）。</summary>
public sealed class TestApp : Application
{
    /// <inheritdoc />
    public override void Initialize()
    {
        Styles.Add(new StyleInclude(new Uri("avares://MusicSoftware.Sampler.Avalonia.Tests/"))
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

/// <summary>画面のスレッドでテストを動かす（画面の処理は1回の Run で終える）。</summary>
public static class Ui
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    /// <summary>画面のスレッドで実行して終わるまで待つ。</summary>
    public static void Run(Action action) => Session.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();
}

/// <summary>部品を 1 つ置いたウィンドウを出し、描く・マウスで操作する。</summary>
public sealed class TestWindow : IDisposable
{
    /// <summary>作成して表示する。</summary>
    public TestWindow(Control content, double width = 1200, double height = 700)
    {
        Window = new Window { Width = width, Height = height, Content = content };
        Window.Show();
        Flush();
    }

    /// <summary>ウィンドウ</summary>
    public Window Window { get; }

    /// <summary>今の画面を描く（Render を通す）。</summary>
    public void Render()
    {
        Flush();
        Assert.NotNull(Window.CaptureRenderedFrame());
    }

    /// <summary>たまった画面の処理を進める。</summary>
    public static void Flush() => Dispatcher.UIThread.RunJobs();

    /// <summary>部品の中の位置（左上から）をウィンドウの位置に直す。</summary>
    public Point At(Control control, double x, double y) =>
        control.TranslatePoint(new Point(x, y), Window) ?? throw new InvalidOperationException("位置を求められません。");

    /// <summary>部品の真ん中のウィンドウ上の位置。</summary>
    public Point CenterOf(Control control) => At(control, control.Bounds.Width / 2, control.Bounds.Height / 2);

    /// <summary>押す。</summary>
    public void Down(Point p, MouseButton button = MouseButton.Left)
    {
        Window.MouseDown(p, button);
        Flush();
    }

    /// <summary>動かす。</summary>
    public void Move(Point p)
    {
        Window.MouseMove(p);
        Flush();
    }

    /// <summary>離す。</summary>
    public void Up(Point p, MouseButton button = MouseButton.Left)
    {
        Window.MouseUp(p, button);
        Flush();
    }

    /// <summary>クリックする。</summary>
    public void Click(Control control)
    {
        Flush();
        Window.UpdateLayout(); // 表示の変化で位置がずれていることがあるので、並べ直してから位置を求める
        Point p = CenterOf(control);
        Down(p);
        Up(p);
    }

    /// <inheritdoc />
    public void Dispose() => Window.Close();
}
