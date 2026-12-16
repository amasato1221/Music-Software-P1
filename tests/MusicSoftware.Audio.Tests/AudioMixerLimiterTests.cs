using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Mixing;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>共通ミキサーの出口の音割れ防止（Issue #246）のテスト。</summary>
public class AudioMixerLimiterTests
{
    [Fact]
    public void 初期値は音割れ防止が有効で_足して0dBを超えても上限に収まる()
    {
        var mixer = new AudioMixer();
        Assert.True(mixer.LimiterEnabled);
        mixer.AddSource(new ConstantSource(48000, 2, 0.75f), "A");
        mixer.AddSource(new ConstantSource(48000, 2, 0.5f), "B");
        var buffer = new float[64];
        mixer.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(PeakLimiter.DefaultCeiling, v, 5));
    }

    [Fact]
    public void 無効にすると_0dBを超えた値をそのまま出す()
    {
        var mixer = new AudioMixer { LimiterEnabled = false };
        Assert.False(mixer.LimiterEnabled);
        mixer.AddSource(new ConstantSource(48000, 2, 0.75f), "A");
        mixer.AddSource(new ConstantSource(48000, 2, 0.5f), "B");
        var buffer = new float[8];
        mixer.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(1.25f, v, 5));
    }

    [Fact]
    public void 全体音量で下げて上限より小さくなれば_リミッターは働かない()
    {
        var mixer = new AudioMixer { MasterVolume = 0.5f };
        mixer.AddSource(new ConstantSource(48000, 2, 1.5f), "A");
        var buffer = new float[8];
        mixer.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(0.75f, v, 5));
    }

    [Fact]
    public void 出力の既定の実装は_常に有効で_設定しても変わらない()
    {
        IAudioOutput output = new MinimalOutput();
        Assert.True(output.LimiterEnabled);
        output.LimiterEnabled = false;
        Assert.True(output.LimiterEnabled);
    }

    /// <summary>LimiterEnabled を実装しない出力（既定の実装の確認用）</summary>
    private sealed class MinimalOutput : IAudioOutput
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
}
