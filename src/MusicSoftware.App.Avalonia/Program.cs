using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Velopack;

namespace MusicSoftware.App.Avalonia;

/// <summary>アプリの入口（Avalonia 版）。</summary>
[ExcludeFromCodeCoverage(Justification = "起動の入口。組み立ては AppHost・MainWindow のテストで確かめる")]
public static class Program
{
    /// <summary>
    /// 最初に Velopack の処理（インストール・更新・アンインストール時のフック）を実行し、
    /// その後に Avalonia のアプリを起動する。Velopack が処理を終えた場合はここで終了することがある。
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().SetArgs(args).Run();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>Avalonia のアプリの設定（デザイナーも使う）。</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()

            // Mac のアプリ名のメニューは自前で日本語の項目を出す（Avalonia が足す英語の Quit などは出さない。Issue #123）
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
            .LogToTrace();
}
