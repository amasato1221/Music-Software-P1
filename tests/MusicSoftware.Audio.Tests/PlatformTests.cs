using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Settings;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>OS ごとの部品の約束事（既定の実装）のテスト。</summary>
public class PlatformTests
{
    [Fact]
    public void 出力の既定の実装_排他モードなし_方式付きの開始は方式を無視して開く()
    {
        var output = new FakeOutputDevice();
        IAudioOutputDevice device = output;
        Assert.False(device.SupportsExclusiveMode);
        Assert.False(device.IsExclusive);
        device.Start("dev", 30, AudioOutputMode.Exclusive);
        Assert.Equal(("dev", 30), output.LastStart);
        device.Start(null, 50, AudioOutputMode.Shared);
        Assert.Equal((null, 50), output.LastStart);
        device.Start("dev2", 20, AudioOutputMode.Asio, "ドライバー");
        Assert.Equal(("dev2", 20), output.LastStart);
        Assert.Empty(device.GetAsioDrivers());
        device.ShowAsioControlPanel("ドライバー");      // 何もしない
        Assert.Equal(AudioOutputMode.Shared, device.ActiveMode);
    }

    [Theory]
    [InlineData(false, AudioOutputMode.Shared)]
    [InlineData(true, AudioOutputMode.Exclusive)]
    public void 出力の既定の実装_今の方式は排他かどうかで決まる(bool exclusive, AudioOutputMode expected)
    {
        IAudioOutput output = new ExclusiveFlagOutput(exclusive);
        Assert.Equal(expected, output.ActiveMode);
    }

    [Fact]
    public void 入力の既定の実装_遅れは0()
    {
        IAudioInput input = new FakeInputDevice();
        Assert.Equal(TimeSpan.Zero, input.Latency);
    }

    [Theory]
    [InlineData("a.aiff", true)]
    [InlineData("a.AIF", true)]
    [InlineData("a.wav", false)]
    [InlineData("a", false)]
    public void AIFFかどうかは拡張子で決める(string path, bool expected)
    {
        Assert.Equal(expected, BasicAudioFileReaders.IsAiff(path));
    }

    [Theory]
    [InlineData("a.wav", true)]
    [InlineData("a.WAV", true)]
    [InlineData("a.mp3", false)]
    public void WAVかどうかは拡張子で決める(string path, bool expected)
    {
        Assert.Equal(expected, BasicAudioFileReaders.IsWave(path));
    }

    [Fact]
    public void 既定の読み込みは_WAVとAIFFを開ける()
    {
        using var files = new TestAudioFiles();
        string wav = files.WriteWave("a.wav", 480);
        string aiff = files.WriteAiff("b.aiff", 480);
        IAudioFileReaders readers = BasicAudioFileReaders.Instance;

        Assert.Equal("音声ファイル|*.wav;*.aiff;*.aif|すべてのファイル|*.*", readers.DialogFilter);
        using (WaveStream s = readers.OpenForEditing(wav))
        {
            Assert.IsType<WaveFileReader>(s);
            Assert.Equal(TimeSpan.FromMilliseconds(10), s.TotalTime);
        }

        using (WaveStream s = readers.OpenForPlayback(aiff))
        {
            Assert.IsType<AiffFileReader>(s);
        }
    }

    [Fact]
    public void WAVとして読めないファイルは_例外()
    {
        using var files = new TestAudioFiles();
        string broken = files.WriteBroken("a.mp3");
        Assert.ThrowsAny<Exception>(() => BasicAudioFileReaders.Instance.OpenForEditing(broken));
    }

    [Fact]
    public void サンプルとして読めるものは_そのまま使う()
    {
        using var stream = new SampleWaveStream();
        Assert.Same(stream, stream.AsSamples());
    }

    [Fact]
    public void サンプルとして読めないものは_変換をはさむ()
    {
        using var files = new TestAudioFiles();
        using var reader = new WaveFileReader(files.WriteWave("a.wav", 10));
        ISampleProvider samples = reader.AsSamples();
        Assert.NotSame(reader, samples);
        var buffer = new float[4];
        Assert.Equal(4, samples.Read(buffer));
        Assert.Equal(0.001f, buffer[2], 5);
    }

    [Fact]
    public void ストリームがなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => AudioFileStreams.AsSamples(null!));
    }

    [Fact]
    public void MP3を使えない環境では_使えない扱いで_変換は例外()
    {
        IMp3FileEncoder encoder = UnsupportedMp3FileEncoder.Instance;
        Assert.False(encoder.IsAvailable);
        Assert.Throws<NotSupportedException>(() => encoder.Encode("a.wav", "a.mp3", 192));
    }

    [Fact]
    public void モードに渡す部品の既定は_どのOSでも動くもの()
    {
        var context = new ModeContext
        {
            Dispatcher = null!,
            Dialogs = null!,
            Settings = null!,
            Logger = NullLogger.Instance,
            Status = null!,
            Navigator = null!,
            AudioOutput = null!,
            AudioInput = null!,
            MidiInput = null!,
            SynthesizerFactory = null!,
            PlaylistSink = null!,
        };

        Assert.Same(BasicAudioFileReaders.Instance, context.AudioFiles);
        Assert.Same(UnsupportedMp3FileEncoder.Instance, context.Mp3Encoder);
        Assert.Same(UnsupportedDesktopShell.Instance, context.DesktopShell);
    }

    [Fact]
    public void OSごとの部品のまとめは_渡したものを返す()
    {
        var output = new FakeOutputDevice();
        var input = new FakeInputDevice();
        var midi = new FakeMidiDevice();
        var converter = new FakeConverter();
        var platform = new PlatformServices
        {
            AudioOutput = output,
            AudioInput = input,
            MidiInput = midi,
            AudioFiles = BasicAudioFileReaders.Instance,
            Mp3Encoder = UnsupportedMp3FileEncoder.Instance,
            DesktopShell = UnsupportedDesktopShell.Instance,
            WavConverter = converter,
        };

        Assert.Same(output, platform.AudioOutput);
        Assert.Same(input, platform.AudioInput);
        Assert.Same(midi, platform.MidiInput);
        Assert.Same(BasicAudioFileReaders.Instance, platform.AudioFiles);
        Assert.Same(UnsupportedMp3FileEncoder.Instance, platform.Mp3Encoder);
        Assert.Same(UnsupportedDesktopShell.Instance, platform.DesktopShell);
        Assert.Same(converter, platform.WavConverter);
    }

    /// <summary>サンプルとしても読める WaveStream（Windows の AudioFileReader の代わり）</summary>
    private sealed class SampleWaveStream : WaveStream, ISampleProvider
    {
        public override WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public override long Length => 0;

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count) => 0;

        public int Read(Span<float> buffer) => 0;
    }

    private sealed class FakeOutputDevice : IAudioOutputDevice
    {
        public event EventHandler? DeviceChanged
        {
            add { }
            remove { }
        }

        public WaveFormat MixFormat => WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public float MasterVolume { get; set; }

        public string DeviceName => "偽物";

        public TimeSpan Latency => TimeSpan.Zero;

        public IDisposable AddSource(ISampleProvider source, string name) => throw new NotSupportedException();

        public IReadOnlyList<AudioDeviceInfo> GetDevices() => Array.Empty<AudioDeviceInfo>();

        public (string? DeviceId, int BufferMs)? LastStart { get; private set; }

        public void Start(string? deviceId, int bufferMs) => LastStart = (deviceId, bufferMs);

        public void Dispose()
        {
        }
    }

    private sealed class ExclusiveFlagOutput(bool exclusive) : IAudioOutput
    {
        public event EventHandler? DeviceChanged
        {
            add { }
            remove { }
        }

        public WaveFormat MixFormat => WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public float MasterVolume { get; set; }

        public string DeviceName => "偽物";

        public TimeSpan Latency => TimeSpan.Zero;

        public bool IsExclusive => exclusive;

        public IDisposable AddSource(ISampleProvider source, string name) => throw new NotSupportedException();
    }

    private sealed class FakeInputDevice : IAudioInputDevice
    {
        public event EventHandler<AudioInputEventArgs>? DataAvailable
        {
            add { }
            remove { }
        }

        public event EventHandler<Exception?>? Stopped
        {
            add { }
            remove { }
        }

        public bool IsRunning => false;

        public WaveFormat? CurrentFormat => null;

        public IReadOnlyList<AudioDeviceInfo> GetDevices() => Array.Empty<AudioDeviceInfo>();

        public void Start(string? deviceId, WaveFormat requestedFormat)
        {
        }

        public void Stop()
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeMidiDevice : IMidiInputDevice
    {
        public event EventHandler<MidiMessage>? MessageReceived
        {
            add { }
            remove { }
        }

        public string? CurrentDevice => null;

        public IReadOnlyList<string> GetDevices() => Array.Empty<string>();

        public void Open(string? deviceName)
        {
        }

        public void Close()
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeConverter : IAudioFileConverter
    {
        public void ConvertToWav(string source, string destination)
        {
        }
    }
}
