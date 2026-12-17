using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Mac.Audio;
using MusicSoftware.Platform.Mac.Files;
using MusicSoftware.Platform.Mac.Midi;
using MusicSoftware.Platform.Mac.Shell;

namespace MusicSoftware.Platform.Mac.Tests;

/// <summary>PortAudio のデバイスの選び方と、Mac 用の部品のまとめのテスト。</summary>
public class AudioTests
{
    private static readonly PortAudioDevice[] Devices =
    {
        new(0, "内蔵マイク", 1, 0),
        new(1, "内蔵スピーカー", 0, 2),
        new(2, "オーディオIF", 2, 2),
    };

    [Fact]
    public void 出力の一覧は_出力のあるデバイスだけで_既定に印を付ける()
    {
        IReadOnlyList<AudioDeviceInfo> list = PortAudioDevices.ToInfos(Devices, 1, output: true);
        Assert.Equal(
            new[] { new AudioDeviceInfo("内蔵スピーカー", "内蔵スピーカー", true), new AudioDeviceInfo("オーディオIF", "オーディオIF", false) },
            list);
    }

    [Fact]
    public void 入力の一覧は_入力のあるデバイスだけ()
    {
        IReadOnlyList<AudioDeviceInfo> list = PortAudioDevices.ToInfos(Devices, 0, output: false);
        Assert.Equal(new[] { "内蔵マイク", "オーディオIF" }, list.Select(d => d.Id));
        Assert.True(list[0].IsDefault);
    }

    /// <summary>判定「ID の指定があるか」「既定があるか」「名前が一致するか」「その向きに使えるか」の組み合わせ</summary>
    [Theory]
    [InlineData(null, 1, true, 1)]
    [InlineData(null, -1, true, -1)]
    [InlineData("オーディオIF", 1, true, 2)]
    [InlineData("内蔵マイク", 1, true, -1)]
    [InlineData("内蔵マイク", 1, false, 0)]
    [InlineData("ない", 1, true, -1)]
    public void 開くデバイスの番号を決める(string? id, int defaultIndex, bool output, int expected)
    {
        Assert.Equal(expected, PortAudioDevices.Resolve(Devices, id, defaultIndex, output));
    }

    [Theory]
    [InlineData(2, 2, 2)]
    [InlineData(2, 1, 1)]
    [InlineData(1, 2, 1)]
    [InlineData(2, 0, 1)]
    public void 録音のチャンネル数は_希望とデバイスの小さいほうで最低1(int requested, int max, int expected)
    {
        Assert.Equal(expected, PortAudioInput.InputChannels(requested, max));
    }

    [Fact]
    public void Macの出力は_音割れ防止の設定をミキサーへ伝える()
    {
        using var output = new PortAudioOutput(NullLogger.Instance);
        Assert.True(output.LimiterEnabled);
        output.LimiterEnabled = false;
        Assert.False(output.LimiterEnabled);
        output.LimiterEnabled = true;
        Assert.True(output.LimiterEnabled);
    }

    [Fact]
    public void Mac用の部品のまとめ()
    {
        PlatformServices platform = MacPlatform.Create(NullLogger.Instance, Path.GetTempPath());

        Assert.IsType<PortAudioOutput>(platform.AudioOutput);
        Assert.IsType<PortAudioInput>(platform.AudioInput);
        Assert.IsType<MusicSoftware.Audio.Midi.MidiInputHub>(platform.MidiInput);   // 1台用の CoreMidiInput を機器ごとに束ねる（Issue #175）
        Assert.IsType<MacAudioFileReaders>(platform.AudioFiles);
        Assert.Same(UnsupportedMp3FileEncoder.Instance, platform.Mp3Encoder);
        Assert.IsType<MacDesktopShell>(platform.DesktopShell);
        Assert.IsType<AfconvertWavConverter>(platform.WavConverter);
    }

    [Fact]
    public void 出力は_開く前は未接続で_破棄しても開かない()
    {
        var output = new PortAudioOutput(NullLogger.Instance);
        Assert.False(output.IsDeviceOpen);
        Assert.Equal("（未接続）", output.DeviceName);
        Assert.Equal(TimeSpan.FromMilliseconds(50), output.Latency);
        output.MasterVolume = 0.5f;
        Assert.Equal(0.5f, output.MasterVolume);
        Assert.Equal(48000, output.MixFormat.SampleRate);
        output.Dispose();
        output.Start(null, 50);
        Assert.False(output.IsDeviceOpen);
    }

    [Fact]
    public void 録音は_開く前は止まっている()
    {
        var input = new PortAudioInput(NullLogger.Instance);
        int stopped = 0;
        input.Stopped += (_, _) => stopped++;
        Assert.False(input.IsRunning);
        Assert.Null(input.CurrentFormat);
        input.Stop();
        input.Dispose();
        Assert.Equal(0, stopped);
    }

    [Fact]
    public void 部品がなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PortAudioOutput(null!));
        Assert.Throws<ArgumentNullException>(() => new PortAudioInput(null!));
        Assert.Throws<ArgumentNullException>(() => new CoreMidiInput(null!));
    }
}
