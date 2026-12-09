using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Xunit;

// Avalonia の画面のスレッドはテスト全体で一つなので、テストクラスを並行して動かさない
// （並行させると、画面のスレッドの準備が別のスレッドと重なり Windows の CI で失敗する）
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>テスト用のアプリ（共通の配色を読み込む）。</summary>
public sealed class TestApp : Application
{
    /// <inheritdoc />
    public override void Initialize()
    {
        Styles.Add(new StyleInclude(new Uri("avares://MusicSoftware.Shared.Avalonia.Tests/"))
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

/// <summary>画面のスレッドでテストを動かす。</summary>
public static class Ui
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    /// <summary>画面のスレッドで実行して終わるまで待つ。</summary>
    public static void Run(Action action) => Session.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>画面のスレッドで実行して結果を返す。</summary>
    public static T Run<T>(Func<T> func) => Session.Dispatch(func, CancellationToken.None).GetAwaiter().GetResult();
}
