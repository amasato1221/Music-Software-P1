using MusicSoftware.Core.Settings;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>設定「音割れを防ぐ」（出口のリミッター、Issue #246）のテスト。</summary>
public class OutputLimiterSettingsTests
{
    [Fact]
    public void 初期値は有効()
    {
        Assert.True(new AppSettings().OutputLimiter);
    }

    [Fact]
    public void 前の版で保存した設定ファイル_項目なし_を読むと有効になる()
    {
        string path = Path.Combine(Path.GetTempPath(), "limiter-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{\"app\":{\"bufferMs\":80}}");
            var store = new JsonSettingsStore(path);
            AppSettings loaded = store.Load<AppSettings>("app");
            Assert.Equal(80, loaded.BufferMs);
            Assert.True(loaded.OutputLimiter);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 無効にして保存すると_読み直しても無効()
    {
        string path = Path.Combine(Path.GetTempPath(), "limiter-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new JsonSettingsStore(path);
            store.Save("app", new AppSettings { OutputLimiter = false });
            store.Flush();
            Assert.False(new JsonSettingsStore(path).Load<AppSettings>("app").OutputLimiter);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void 設定画面で切り替えると_新しい設定に入り_出力デバイスは開き直さない(bool before, bool after)
    {
        var current = new AppSettings { OutputLimiter = before };
        var vm = new SettingsViewModel(current, Array.Empty<DeviceChoice>(), Array.Empty<string>());
        Assert.Equal(before, vm.OutputLimiter);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.OutputLimiter = after;

        Assert.Contains(nameof(SettingsViewModel.OutputLimiter), changed);
        Assert.Equal(after, vm.ToSettings().OutputLimiter);
        Assert.False(vm.AudioChanged);   // リミッターはすぐ反映できるので、デバイスを開き直さない
    }
}
