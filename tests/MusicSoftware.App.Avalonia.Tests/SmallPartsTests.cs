using Avalonia.Input;
using MusicSoftware.App.Avalonia;
using MusicSoftware.App.Avalonia.Docking;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.App.Avalonia.Tests;

public class AppFilesTests
{
    [Fact]
    public void ログのフォルダに作れればファイルのログ()
    {
        string folder = Path.Combine(Path.GetTempPath(), "msp1-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            IAppLogger logger = AppFiles.CreateLogger(folder);
            Assert.IsType<FileLogger>(logger);
            logger.Info("テストの行");
            Assert.Contains("テストの行", AppFiles.ReadTodayLog(logger));

            // 消されていたら読めない
            File.Delete(((FileLogger)logger).CurrentFilePath);
            Assert.Null(AppFiles.ReadTodayLog(logger));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void ログのフォルダが作れなければログなし()
    {
        string file = Path.GetTempFileName();
        try
        {
            Assert.Same(NullLogger.Instance, AppFiles.CreateLogger(Path.Combine(file, "下")));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void 既定の場所にログを作る() => Assert.NotNull(AppFiles.CreateLogger());

    [Fact]
    public void ファイルのログでなければ読まない() => Assert.Null(AppFiles.ReadTodayLog(NullLogger.Instance));

    [Fact]
    public void 埋め込んだ更新履歴を読む()
    {
        var logger = new ListLogger();
        Assert.Contains("# ", AppFiles.ReadEmbeddedChangelog(typeof(App).Assembly, logger));
        Assert.Null(AppFiles.ReadEmbeddedChangelog(typeof(App).Assembly, logger, "ない.md"));
        Assert.Null(AppFiles.ReadEmbeddedChangelog(typeof(App).Assembly, logger, null!));
        Assert.Equal(new[] { "W 更新履歴を読めませんでした" }, logger.Lines);
    }

    [Fact]
    public void Mac用の一時フォルダ() => Assert.EndsWith("MusicSoftwareP1", PlatformFactory.MacTempFolder);
}

public class MenuGestureTests
{
    [Fact]
    public void キーがなければ出さない() => Assert.Null(MenuGesture.From(null, OsKind.Windows));

    [Theory]
    [InlineData("ないキー")]
    [InlineData("1")]
    public void Avaloniaにないキー名と数字だけの名前は出さない(string key) => Assert.Null(MenuGesture.From(new KeyChord(key, Ctrl: true), OsKind.Windows));

    [Theory]
    [InlineData(OsKind.Windows, true, true, true, KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt)]
    [InlineData(OsKind.MacOS, true, false, false, KeyModifiers.Meta)]
    [InlineData(OsKind.Windows, false, false, false, KeyModifiers.None)]
    [InlineData(OsKind.MacOS, false, true, true, KeyModifiers.Shift | KeyModifiers.Alt)]
    public void 修飾キーをOSに合わせる(OsKind os, bool ctrl, bool shift, bool alt, KeyModifiers expected)
    {
        KeyGesture gesture = MenuGesture.From(new KeyChord("D1", ctrl, shift, alt), os)!;
        Assert.Equal(Key.D1, gesture.Key);
        Assert.Equal(expected, gesture.KeyModifiers);
    }

    [Fact]
    public void WPFの名前のキーも読める() => Assert.Equal(Key.OemComma, MenuGesture.From(new KeyChord("OemComma"), OsKind.Windows)!.Key);
}

public class DockStateTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("{壊れている")]
    public void 読めない配置はnull(string? json) => Assert.Null(DockLayoutState.FromJson(json));

    [Fact]
    public void 文字列にして読み戻せる()
    {
        var state = new DockLayoutState
        {
            Root = new DockNodeState
            {
                Kind = DockNodeKind.Row,
                Children = new() { new DockNodeState { Kind = DockNodeKind.Documents, Ids = new() { "player" }, ActiveId = "player", Proportion = 0.7 } },
            },
            HiddenPanels = new() { "browser" },
        };
        DockLayoutState back = DockLayoutState.FromJson(state.ToJson())!;
        Assert.True(back.IsUsable);
        Assert.Equal(DockNodeKind.Row, back.Root!.Kind);
        Assert.True(double.IsNaN(back.Root.Proportion));
        Assert.Equal(0.7, back.Root.Children![0].Proportion);
        Assert.Equal("player", back.Root.Children[0].ActiveId);
        Assert.Equal(new[] { "browser" }, back.HiddenPanels);
        Assert.Contains("\"Row\"", state.ToJson());
    }

    [Fact]
    public void 中身がないか版が違えば使わない()
    {
        Assert.False(new DockLayoutState().IsUsable);
        Assert.False(new DockLayoutState { Root = new DockNodeState(), Version = 99 }.IsUsable);
        Assert.True(new DockLayoutState { Root = new DockNodeState() }.IsUsable);
        Assert.Null(new DockLayoutSettings().Layout);
    }

    [Theory]
    [InlineData(320, 1200, 320.0 / 1200)]
    [InlineData(10, 1200, DockProportions.Min)]
    [InlineData(1000, 1200, DockProportions.Max)]
    [InlineData(double.NaN, 1200, DockProportions.Min)]
    [InlineData(320, double.NaN, DockProportions.Min)]
    [InlineData(320, 0, DockProportions.Min)]
    public void 大きさを割合にする(double size, double reference, double expected) =>
        Assert.Equal(expected, DockProportions.FromSize(size, reference), 6);

    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(1, 1)]
    [InlineData(0, double.NaN)]
    [InlineData(1.5, double.NaN)]
    [InlineData(double.NaN, double.NaN)]
    public void 保存した割合を確かめる(double proportion, double expected) =>
        Assert.Equal(expected, DockProportions.Sanitize(proportion));
}
