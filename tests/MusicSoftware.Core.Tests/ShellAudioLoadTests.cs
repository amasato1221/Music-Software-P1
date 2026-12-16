using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>ステータスバーの音声処理の負荷と音切れの案内（Issue #189）のテスト。docs/tests/共通基盤_テスト仕様書.md 3.31。</summary>
public class ShellAudioLoadTests
{
    private readonly MemorySettingsStore _settings = new();

    private ShellViewModel Create()
    {
        var shell = new ShellViewModel(new[] { new FakeMode("player", 10) }, _settings, new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), "0.15.0");
        shell.Initialize();
        return shell;
    }

    [Fact]
    public void はじめは空で案内なし()
    {
        ShellViewModel shell = Create();
        Assert.Equal("", shell.AudioLoadText);
        Assert.False(shell.IsAudioLoadHigh);
        Assert.False(shell.ShowBufferAdvice);
    }

    [Theory]
    [InlineData(0.234, "負荷 23%", false)]
    [InlineData(0.799, "負荷 80%", false)]   // 表示は四捨五入、判定は 0.8 未満
    [InlineData(0.8, "負荷 80%", true)]      // 境界
    [InlineData(1.5, "負荷 150%", true)]
    [InlineData(-1.0, "負荷 0%", false)]
    [InlineData(double.NaN, "負荷 0%", false)]
    public void 負荷を百分率で出し_80パーセント以上は高い(double load, string text, bool high)
    {
        ShellViewModel shell = Create();
        shell.UpdateAudioLoad(load, 0);
        Assert.Equal(text, shell.AudioLoadText);
        Assert.Equal(high, shell.IsAudioLoadHigh);
    }

    [Fact]
    public void 最初の回数は覚えるだけ_増えたら知らせて案内を出す_増えなければ何もしない()
    {
        ShellViewModel shell = Create();
        shell.UpdateAudioLoad(0.1, 3);   // 起動前の分は知らせない
        Assert.False(shell.ShowBufferAdvice);
        Assert.NotEqual(ShellViewModel.DropoutMessage, shell.StatusMessage);

        shell.UpdateAudioLoad(0.1, 3);
        Assert.False(shell.ShowBufferAdvice);

        shell.UpdateAudioLoad(1.2, 4);
        Assert.True(shell.ShowBufferAdvice);
        Assert.Equal(ShellViewModel.DropoutMessage, shell.StatusMessage);
    }

    [Fact]
    public void 案内を押すと消えて設定を開く()
    {
        ShellViewModel shell = Create();
        int opened = 0;
        shell.SettingsRequested += (_, _) => opened++;
        shell.UpdateAudioLoad(0, 0);
        shell.UpdateAudioLoad(1.0, 1);
        shell.OpenBufferSettings();
        Assert.False(shell.ShowBufferAdvice);
        Assert.Equal(1, opened);
    }
}
