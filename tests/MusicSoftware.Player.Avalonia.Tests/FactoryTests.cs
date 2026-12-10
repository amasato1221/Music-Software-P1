using MusicSoftware.Core.Platform;
using MusicSoftware.Player.Avalonia;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>プレイヤーの作成元（ロジックと画面をそろえる）。</summary>
public sealed class FactoryTests
{
    [Fact]
    public void 部品を渡して作ると_モードと画面ができ_定期処理が動き_片付けで止まる() => Ui.Run(() =>
    {
        var f = new PlayerFixture();
        using var factory = new PlayerModeViewFactory(f.Context, f.Deps);

        Assert.IsType<PlayerViewModel>(factory.Module.ViewModel);
        var view = Assert.IsType<PlayerView>(factory.CreateView());
        Assert.Same(factory.Module.ViewModel, view.DataContext);
        Assert.True(factory.IsTicking);

        // 定期処理で再生位置が画面に届く
        ((PlayerViewModel)factory.Module.ViewModel).AddFiles([TestPaths.Song(0)], playNow: true);
        f.Engine.Position = TimeSpan.FromSeconds(12);
        RunLoopUntil(() => ((PlayerViewModel)factory.Module.ViewModel).PositionSeconds >= 12);

        Assert.Equal(12, ((PlayerViewModel)factory.Module.ViewModel).PositionSeconds);
        factory.Dispose();
        Assert.False(factory.IsTicking);
    });

    /// <summary>
    /// 画面の処理（タイマーを含む）を、条件を満たすまで少しずつ回す（遅い CI でも通るよう、時間ではなく結果で待つ。最大 30 秒）。
    /// </summary>
    private static void RunLoopUntil(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(30);
        while (!condition() && DateTime.UtcNow < limit)
        {
            var frame = new global::Avalonia.Threading.DispatcherFrame();
            global::Avalonia.Threading.DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(50));
            global::Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
        }
    }

    [Fact]
    public void 引数がないときは例外() => Ui.Run(() =>
    {
        var f = new PlayerFixture();
        Assert.Throws<ArgumentNullException>(() => new PlayerModeViewFactory(null!, f.Deps));
        Assert.Throws<ArgumentNullException>(() => new PlayerModeViewFactory(f.Context, null!));
        Assert.Throws<ArgumentNullException>(() => PlayerModeViewFactory.CreateDependencies(null!, OsKind.Windows));
    });

    // 判定条件：Windows か（真なら同梱ツールは .exe 付き・VC++ ランタイムを確認する、偽なら拡張子なし・確認しない）。
    // YouTube 取り込みはどの OS でも入れる（Mac は MP3 以外の形式で取り込める）
    [Theory]
    [InlineData(OsKind.Windows, ".exe")]
    [InlineData(OsKind.MacOS, "")]
    [InlineData(OsKind.Other, "")]
    public void OSに合わせて部品をそろえる(OsKind os, string extension)
    {
        bool isWindows = os == OsKind.Windows;
        var f = new PlayerFixture();
        PlayerDependencies deps = PlayerModeViewFactory.CreateDependencies(f.Context, os);

        Assert.NotNull(deps.Engine);
        Assert.NotNull(deps.StemSeparation);
        Assert.NotNull(deps.YouTube);
        Assert.Equal(extension, deps.YouTube!.Tools.ExecutableExtension);
        Assert.EndsWith("yt-dlp" + extension, deps.YouTube.Tools.BundledYtDlp, StringComparison.Ordinal);
        Assert.NotNull(deps.StemSeparation!.TrackConversion);

        // 採譜の AI モデルはアプリのフォルダに同梱されている（ビルドで写される）ので開ける
        using (deps.StemSeparation.TrackConversion!.Value.Item2.OpenNoteModel())
        {
        }
        if (isWindows)
        {
            // この PC の状態で結果は変わるが、確認そのものは動く
            _ = deps.StemSeparation.CheckRuntime();
        }
        else
        {
            Assert.Null(deps.StemSeparation.CheckRuntime());
        }
    }

    [Fact]
    public void 本物の部品で作れる() => Ui.Run(() =>
    {
        using var factory = new PlayerModeViewFactory(new PlayerFixture().Context);
        var vm = (PlayerViewModel)factory.Module.ViewModel;
        Assert.NotNull(vm.YouTubeImport);
        Assert.NotNull(vm.StemSeparation);
    });

    [Fact]
    public void ファイルの版_無ければnull_あれば版()
    {
        Assert.Null(PlayerModeViewFactory.NativeFileVersion(Path.Combine(Path.GetTempPath(), "ない.dll")));
        Assert.NotNull(PlayerModeViewFactory.NativeFileVersion(typeof(PlayerModeViewFactory).Assembly.Location));
    }
}
