using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Dock.Avalonia.Themes.Fluent;

// Avalonia の画面のスレッドはテスト全体で一つなので、テストクラスを並行して動かさない
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>テスト用のアプリ（アプリと同じ配色・ドッキング部品の配色を読み込む）。</summary>
public sealed class TestApp : Application
{
    /// <inheritdoc />
    public override void Initialize()
    {
        Styles.Add(new StyleInclude(new Uri("avares://MusicSoftware.App.Avalonia.Tests/"))
        {
            Source = new Uri("avares://MusicSoftware.Shared.Avalonia/Theme/DarkTheme.axaml"),
        });
        Styles.Add(new DockFluentTheme());
    }

    /// <summary>ヘッドレスで、Skia で実際に描く設定にする。</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>画面のスレッドでテストを動かす。</summary>
public static class Ui
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    /// <summary>画面のスレッドで実行して終わるまで待つ。</summary>
    public static void Run(Action action) => Session.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>画面のスレッドで非同期の処理を実行して終わるまで待つ。</summary>
    public static void RunAsync(Func<Task> action) => Session.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>たまった画面の処理を進める。</summary>
    public static void Flush() => Dispatcher.UIThread.RunJobs();
}
