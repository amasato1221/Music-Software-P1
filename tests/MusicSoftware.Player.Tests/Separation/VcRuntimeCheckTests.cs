using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>Visual C++ ランタイムの版の確認と、確認に引っかかったときの画面の動きのテスト。</summary>
public class VcRuntimeCheckTests
{
    private static readonly string App = Path.Combine(Path.GetTempPath(), "app");
    private static readonly string Sys = Path.Combine(Path.GetTempPath(), "system32");

    private static Func<string, Version?> Versions(string? app, string? system) => path =>
        path == Path.Combine(App, VcRuntimeCheck.DllName) ? (app is null ? null : Version.Parse(app))
        : path == Path.Combine(Sys, VcRuntimeCheck.DllName) ? (system is null ? null : Version.Parse(system))
        : throw new InvalidOperationException(path);

    // アプリのフォルダの版, System32 の版 → 問題の種類（null は問題なし）
    [Theory]
    [InlineData("14.44.35211.0", null, null)]              // 同梱あり（リリース版）
    [InlineData("14.44.35211.0", "14.36.32532.0", null)]   // 同梱が優先される（PC の古い版は使われない）
    [InlineData("14.50.1.0", null, null)]
    [InlineData("14.44.0.0", null, null)]                  // ちょうど必要な版
    [InlineData(null, "14.44.35211.0", null)]              // 同梱なし、PC の版が新しい
    [InlineData(null, "14.36.32532.0", "古い")]            // 同梱なし、PC の版が古い（v0.7.0 で落ちた状況）
    [InlineData("14.43.34808.0", "14.50.1.0", "古い")]     // 同梱が古い（同梱のほうが読み込まれる）
    [InlineData(null, null, "見つかりません")]             // どこにもない
    public void ランタイムの版を確かめる(string? app, string? system, string? problem)
    {
        string? result = VcRuntimeCheck.FindProblem(Versions(app, system), App, Sys);

        if (problem is null)
        {
            Assert.Null(result);
        }
        else
        {
            Assert.NotNull(result);
            Assert.Contains(problem, result);
            Assert.Contains(VcRuntimeCheck.DownloadUrl, result);
        }
    }

    [Fact]
    public void 古いときは今の版と必要な版を出す()
    {
        string? result = VcRuntimeCheck.FindProblem(Versions(null, "14.36.32532.0"), App, Sys);

        Assert.Contains("14.36.32532.0", result);
        Assert.Contains("14.44", result);
    }

    [Fact]
    public void 版を返す処理が空なら例外()
    {
        Assert.Throws<ArgumentNullException>(() => VcRuntimeCheck.FindProblem(null!, App, Sys));
    }

    [Fact]
    public async Task ランタイムに問題があれば分離せずに知らせる()
    {
        var f = new SeparationFixture { RuntimeProblem = "ランタイムが古い" };
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, 100);
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Empty(f.OpenedModels);              // AI を読み込まない
        Assert.False(vm.HasStems);
        Assert.False(vm.IsBusy);
        Assert.Equal("Visual C++ ランタイムの更新が必要です。", vm.StatusText);
        Assert.Equal("ランタイムが古い", f.Dialogs.Errors.Single());
        Assert.Contains(f.Logger.Messages, m => m.StartsWith("WARN", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ランタイムに問題があればモデルを取得しない()
    {
        var f = new SeparationFixture { RuntimeProblem = "ランタイムが古い" };
        using var vm = f.CreateViewModel();

        Assert.False(await vm.DownloadModelAsync());

        Assert.Equal(0, f.Dialogs.ConfirmCount);   // 取得の確認も出さない
        Assert.Single(f.Dialogs.Errors);
    }

    [Fact]
    public async Task ランタイムに問題がなければ確認してから取得する()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(new byte[StemModelInfo.MinBytes])) };
        using var vm = f.CreateViewModel();

        Assert.True(await vm.DownloadModelAsync());

        Assert.Equal(1, f.Dialogs.ConfirmCount);
        Assert.Empty(f.Dialogs.Errors);
    }

    [Fact]
    public void 部品の既定はランタイムの確認をしない()
    {
        var deps = new StemSeparationDependencies { OpenDecoder = _ => null!, ModelFolder = "m", DefaultSaveFolder = "s" };
        Assert.Null(deps.CheckRuntime());
    }
}
