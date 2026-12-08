using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>出力先のスピーカーの確認（OutputDeviceCheck・IAudioOutput.IsDeviceOpen の既定値）</summary>
public class OutputDeviceCheckTests
{
    [Fact]
    public void 既定の実装は開いている扱い()
    {
        // IsDeviceOpen を実装していない出力は、これまでどおり鳴らせるものとして扱う
        IAudioOutput output = new MinimalOutput();
        Assert.True(output.IsDeviceOpen);
    }

    [Fact]
    public void 開いていれば_メッセージを出さずに_true()
    {
        var dialogs = new RecordingDialogs();
        Assert.True(OutputDeviceCheck.EnsureReady(new SwitchableOutput { IsDeviceOpen = true }, dialogs));
        Assert.Empty(dialogs.Errors);
    }

    [Fact]
    public void 開いていなければ_メッセージを出して_false()
    {
        var dialogs = new RecordingDialogs();
        Assert.False(OutputDeviceCheck.EnsureReady(new SwitchableOutput { IsDeviceOpen = false }, dialogs));
        (string title, string message) = Assert.Single(dialogs.Errors);
        Assert.Equal(OutputDeviceCheck.Title, title);
        Assert.Equal(OutputDeviceCheck.Message, message);
        Assert.Contains("スピーカー", message);
        Assert.Contains("出力:", message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ModeContext_から確かめる(bool open)
    {
        var dialogs = new RecordingDialogs();
        ModeContext context = CreateContext(new SwitchableOutput { IsDeviceOpen = open }, dialogs);
        Assert.Equal(open, OutputDeviceCheck.EnsureReady(context));
        Assert.Equal(open ? 0 : 1, dialogs.Errors.Count);
    }

    [Fact]
    public void null_は例外()
    {
        var dialogs = new RecordingDialogs();
        Assert.Throws<ArgumentNullException>(() => OutputDeviceCheck.EnsureReady(null!, dialogs));
        Assert.Throws<ArgumentNullException>(() => OutputDeviceCheck.EnsureReady(new SwitchableOutput(), null!));
        Assert.Throws<ArgumentNullException>(() => OutputDeviceCheck.EnsureReady((ModeContext)null!));
    }

    private static ModeContext CreateContext(IAudioOutput output, IDialogService dialogs) => new()
    {
        Dispatcher = null!,
        Dialogs = dialogs,
        Settings = null!,
        Logger = NullLogger.Instance,
        Status = null!,
        Navigator = null!,
        AudioOutput = output,
        AudioInput = null!,
        MidiInput = null!,
        SynthesizerFactory = null!,
        PlaylistSink = null!,
    };

    /// <summary>IsDeviceOpen を実装しない出力（既定値の確認用）</summary>
    private class MinimalOutput : IAudioOutput
    {
        public event EventHandler? DeviceChanged
        {
            add { }
            remove { }
        }

        public WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public float MasterVolume { get; set; } = 1;

        public string DeviceName => "テスト";

        public TimeSpan Latency => TimeSpan.Zero;

        public IDisposable AddSource(ISampleProvider source, string name) => throw new NotSupportedException();
    }

    /// <summary>開いているかを切り替えられる出力</summary>
    private sealed class SwitchableOutput : MinimalOutput, IAudioOutput
    {
        public bool IsDeviceOpen { get; set; } = true;
    }

    private sealed class RecordingDialogs : IDialogService
    {
        public List<(string Title, string Message)> Errors { get; } = new();

        public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => throw new NotSupportedException();

        public string? SaveFile(string title, string filter, string defaultFileName) => throw new NotSupportedException();

        public string? PickFolder(string title) => throw new NotSupportedException();

        public bool Confirm(string title, string message) => throw new NotSupportedException();

        public void ShowError(string title, string message) => Errors.Add((title, message));
    }
}
