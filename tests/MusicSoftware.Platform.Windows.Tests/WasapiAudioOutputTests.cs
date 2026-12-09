using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Windows.Audio;

namespace MusicSoftware.Platform.Windows.Tests;

/// <summary>WasapiAudioOutput の「出力先を開いているか」のテスト（デバイスは開かずに確かめる）。</summary>
public class WasapiAudioOutputTests
{
    [Fact]
    public void 開く前と破棄の後は_開いていない()
    {
        var output = new WasapiAudioOutput(NullLogger.Instance);
        Assert.False(output.IsDeviceOpen);
        Assert.Equal("（未接続）", output.DeviceName);
        output.Dispose();
        Assert.False(output.IsDeviceOpen);
    }
}
