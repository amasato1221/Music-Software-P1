using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests.DataStorage;

/// <summary>設定画面の「データと容量…」と、書き出す前の設定の保存（Issue #183）。</summary>
public class DataStorageShellTests
{
    [Fact]
    public void 設定画面_開く処理がなければ押せない_あれば押すと開く()
    {
        var without = new SettingsViewModel(new AppSettings(), Array.Empty<DeviceChoice>(), Array.Empty<string>());
        int opened = 0;
        var with = new SettingsViewModel(new AppSettings(), Array.Empty<DeviceChoice>(), Array.Empty<string>())
        {
            OpenDataStorage = () => opened++,
        };

        Assert.False(without.OpenDataStorageCommand.CanExecute(null));
        Assert.True(with.OpenDataStorageCommand.CanExecute(null));
        with.OpenDataStorageCommand.Execute(null);
        Assert.Equal(1, opened);
    }

    [Fact]
    public void 今の設定を保存_各モードとアプリ全体を書き出す_失敗したモードがあっても続け_閉じない()
    {
        var ok = new FakeMode("player", 10);
        var broken = new FakeMode("synth", 20) { ThrowOnSave = true };
        var settings = new MemorySettingsStore();
        var logger = new RecordingLogger();
        var shell = new ShellViewModel(new IModeModule[] { ok, broken }, settings, new UpdateCoordinator(new FakeUpdateClient()), new ImmediateDispatcher(), logger, "0.15.0");

        shell.SaveSettingsNow();

        Assert.Contains("Save", ok.Calls);
        Assert.Contains("Save", broken.Calls);
        Assert.DoesNotContain("Dispose", ok.Calls);
        Assert.True(settings.Sections.ContainsKey(ModeIds.App));
        Assert.Equal(1, settings.FlushCount);
        Assert.Contains(logger.Messages, m => m.Contains("設定を保存できませんでした", StringComparison.Ordinal));
    }
}
