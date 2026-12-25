using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using MusicSoftware.Platform.Mac.Shell;

namespace MusicSoftware.Platform.Mac.Tests;

/// <summary>Dock の進み具合と知らせ（Issue #181）のテスト。同じ文なら呼ばないことはどの OS でも、OS の呼び出しは macOS でだけ確かめる。</summary>
public class DockProgressTests
{
    private sealed class WarnLogger : IAppLogger
    {
        public List<string> Warnings { get; } = new();

        public void Info(string message)
        {
        }

        public void Warn(string message, Exception? ex = null) => Warnings.Add(message);

        public void Error(string message, Exception? ex = null)
        {
        }
    }

    private static TaskProgressSummary Normal(double value) => new(TaskProgressState.Normal, value, "書き出し");

    [Fact]
    public void 作る_ログはnullにできない() =>
        Assert.Throws<ArgumentNullException>(() => new MacDockProgress(null!));

    [Fact]
    public void まとめはnullにできない() =>
        Assert.Throws<ArgumentNullException>(() => new MacDockProgress(NullLogger.Instance).Show(null!));

    [Fact]
    public void Mac以外では何も出せず_ログに残して止まらない()
    {
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        var logger = new WarnLogger();
        var dock = new MacDockProgress(logger);

        dock.Show(Normal(0.5));
        dock.Show(Normal(0.509));          // バッジの文（50%）が同じなら呼ばない
        dock.Show(TaskProgressSummary.None);
        dock.Show(TaskProgressSummary.None);
        dock.RequestAttention();

        Assert.Equal(new[] { "Dock の進み具合を出せませんでした", "Dock の進み具合を出せませんでした", "Dock の知らせを出せませんでした" }, logger.Warnings);
    }

    [Fact]
    public void 初めは何も出していないので_処理なしは呼ばない()
    {
        var logger = new WarnLogger();
        new MacDockProgress(logger).Show(TaskProgressSummary.None);
        Assert.Empty(logger.Warnings);
    }

    [MacFact]
    public void Macでは出して消し_知らせられる()
    {
        var logger = new WarnLogger();
        var dock = new MacDockProgress(logger);
        dock.Show(Normal(0.25));
        dock.Show(new TaskProgressSummary(TaskProgressState.Indeterminate, 0, "変換…"));
        dock.Show(TaskProgressSummary.None);
        dock.RequestAttention();
        Assert.Empty(logger.Warnings);
    }
}
