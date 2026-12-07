using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Mixing;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Music;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

public class AudioMixerTests
{
    [Fact]
    public void 形式は48kHzステレオfloat_入力なしは無音を出し続ける()
    {
        var mixer = new AudioMixer();
        Assert.Equal(48000, mixer.WaveFormat.SampleRate);
        Assert.Equal(2, mixer.WaveFormat.Channels);
        Assert.Equal(WaveFormatEncoding.IeeeFloat, mixer.WaveFormat.Encoding);
        var buffer = new float[16];
        Assert.Equal(16, mixer.Read(buffer));
        Assert.All(buffer, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 複数の音を足し合わせる()
    {
        var mixer = new AudioMixer();
        mixer.AddSource(new ConstantSource(48000, 2, 0.25f), "A");
        mixer.AddSource(new ConstantSource(48000, 2, 0.5f), "B");
        var buffer = new float[8];
        mixer.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(0.75f, v, 5));
        Assert.Equal(new[] { "A", "B" }, mixer.SourceNames.OrderBy(x => x));
    }

    [Fact]
    public void Disposeで外れる_二回呼んでもよい()
    {
        var mixer = new AudioMixer();
        IDisposable handle = mixer.AddSource(new ConstantSource(48000, 2, 0.5f), "A");
        handle.Dispose();
        handle.Dispose();
        var buffer = new float[4];
        mixer.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(0f, v));
        Assert.Empty(mixer.SourceNames);
    }

    /// <summary>
    /// 全体音量：判定「volume &lt; 1」の真偽と、0～1 への丸め。
    /// </summary>
    [Theory]
    [InlineData(0.5f, 0.5f, 0.25f)]
    [InlineData(1f, 1f, 0.5f)]
    [InlineData(2f, 1f, 0.5f)]
    [InlineData(-1f, 0f, 0f)]
    public void 全体音量(float set, float expectedVolume, float expectedSample)
    {
        var mixer = new AudioMixer { MasterVolume = set };
        Assert.Equal(expectedVolume, mixer.MasterVolume);
        mixer.AddSource(new ConstantSource(48000, 2, 0.5f), "A");
        var buffer = new float[4];
        mixer.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(expectedSample, v, 5));
    }

    [Fact]
    public void モノラル_ステレオに広げる()
    {
        ISampleProvider adapted = AudioMixer.Adapt(new ConstantSource(48000, 1, 0.3f));
        Assert.Equal(2, adapted.WaveFormat.Channels);
        var buffer = new float[4];
        adapted.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(0.3f, v, 5));
    }

    [Fact]
    public void ステレオ48kHz_そのまま()
    {
        var source = new ConstantSource(48000, 2, 0.3f);
        Assert.Same(source, AudioMixer.Adapt(source));
    }

    /// <summary>サンプリング周波数とチャンネル数の組み合わせ（変換の要否）。</summary>
    [Theory]
    [InlineData(44100, 2)]
    [InlineData(44100, 1)]
    public void 周波数が違う_リサンプリング(int rate, int channels)
    {
        ISampleProvider adapted = AudioMixer.Adapt(new SineSource(rate, 440) is var s && channels == 1 ? s : new ConstantSource(rate, 2, 0.1f));
        Assert.Equal(48000, adapted.WaveFormat.SampleRate);
        Assert.Equal(2, adapted.WaveFormat.Channels);
    }

    /// <summary>判定「チャンネル数 &lt; 1 || チャンネル数 &gt; 2」と浮動小数点以外の拒否。</summary>
    [Fact]
    public void 対応していない形式_例外()
    {
        var mixer = new AudioMixer();
        Assert.Throws<ArgumentException>(() => mixer.AddSource(new ConstantSource(48000, 3, 0), "多チャンネル"));
        Assert.Throws<ArgumentException>(() => mixer.AddSource(new PcmSource(), "PCM"));
        Assert.Throws<ArgumentException>(() => mixer.AddSource(new ZeroChannelSource(), "0ch"));
        Assert.Throws<ArgumentNullException>(() => mixer.AddSource(null!, "x"));
    }

    [Fact]
    public void 名前がnull_空文字として扱う()
    {
        var mixer = new AudioMixer();
        mixer.AddSource(new ConstantSource(48000, 2, 0), null!);
        Assert.Equal(new[] { string.Empty }, mixer.SourceNames);
    }

    private sealed class PcmSource : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = new(48000, 16, 2);

        public int Read(Span<float> buffer) => 0;
    }

    private sealed class ZeroChannelSource : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateCustomFormat(WaveFormatEncoding.IeeeFloat, 48000, 0, 0, 0, 32);

        public int Read(Span<float> buffer) => 0;
    }
}

public class MidiMessageParserTests
{
    private static int Raw(int status, int d1, int d2) => status | (d1 << 8) | (d2 << 16);

    [Fact]
    public void ノートオン()
    {
        MidiMessage m = MidiMessageParser.Parse(Raw(0x91, 60, 100), 5)!.Value;
        Assert.Equal((MidiMessageType.NoteOn, 1, 60, 100, 5L), (m.Type, m.Channel, m.Data1, m.Data2, m.TimestampMs));
    }

    [Fact]
    public void ベロシティ0のノートオン_ノートオフ()
    {
        MidiMessage m = MidiMessageParser.Parse(Raw(0x90, 60, 0), 0)!.Value;
        Assert.Equal(MidiMessageType.NoteOff, m.Type);
    }

    [Fact]
    public void ノートオフ_コントロール_プログラム()
    {
        Assert.Equal(MidiMessageType.NoteOff, MidiMessageParser.Parse(Raw(0x80, 60, 40), 0)!.Value.Type);
        MidiMessage cc = MidiMessageParser.Parse(Raw(0xB0, 64, 127), 0)!.Value;
        Assert.Equal((MidiMessageType.ControlChange, 64, 127), (cc.Type, cc.Data1, cc.Data2));
        MidiMessage pc = MidiMessageParser.Parse(Raw(0xCF, 5, 0), 0)!.Value;
        Assert.Equal((MidiMessageType.ProgramChange, 15, 5), (pc.Type, pc.Channel, pc.Data1));
    }

    [Theory]
    [InlineData(0x00, 0x40, 0)]       // 中央
    [InlineData(0x00, 0x00, -8192)]   // 最小
    [InlineData(0x7F, 0x7F, 8191)]    // 最大
    public void ピッチベンド(int lsb, int msb, int expected)
    {
        Assert.Equal(expected, MidiMessageParser.Parse(Raw(0xE0, lsb, msb), 0)!.Value.Value14);
    }

    [Theory]
    [InlineData(0xF8)]  // タイミングクロック
    [InlineData(0xA0)]  // ポリフォニックキープレッシャー
    [InlineData(0xD0)]  // チャンネルプレッシャー
    public void 対象外_null(int status)
    {
        Assert.Null(MidiMessageParser.Parse(Raw(status, 1, 1), 0));
    }
}

public class NoteUtilTests
{
    [Theory]
    [InlineData(69, 440.0)]
    [InlineData(81, 880.0)]
    [InlineData(60, 261.626)]
    public void 周波数(int note, double hz)
    {
        Assert.Equal(hz, NoteUtil.ToFrequency(note), 2);
    }

    [Theory]
    [InlineData(60, false, "C4")]
    [InlineData(61, true, "C#4")]
    [InlineData(69, false, "A4")]
    [InlineData(0, false, "C-1")]
    [InlineData(-1, false, "B-2")]
    [InlineData(127, false, "G9")]
    public void 黒鍵と音名(int note, bool black, string name)
    {
        Assert.Equal(black, NoteUtil.IsBlackKey(note));
        Assert.Equal(name, NoteUtil.ToName(note));
    }

    /// <summary>判定「note &gt;= 0 &amp;&amp; note &lt;= 127」の条件網羅。</summary>
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(127, true)]
    [InlineData(128, false)]
    public void 範囲内か(int note, bool expected)
    {
        Assert.Equal(expected, NoteUtil.IsValid(note));
    }

    [Theory]
    [InlineData(48, 48, 0)]   // C3（左端）
    [InlineData(50, 48, 1)]   // D3
    [InlineData(49, 48, 0)]   // C#3 → 直前の白鍵 C3
    [InlineData(60, 48, 7)]   // 1オクターブ上の C
    [InlineData(63, 48, 8)]   // D#4 → D4
    public void 白鍵の番号(int note, int lowest, int expected)
    {
        Assert.Equal(expected, NoteUtil.WhiteKeyIndex(note, lowest));
    }
}

public class ContractTypeTests
{
    [Fact]
    public void レコード型と引数_値を保持する()
    {
        var d = new AudioDeviceInfo("id", "名前", true);
        Assert.Equal(("id", "名前", true), (d.Id, d.Name, d.IsDefault));
        var samples = new float[3];
        var e = new AudioInputEventArgs(samples, 2);
        Assert.Same(samples, e.Samples);
        Assert.Equal(2, e.Count);
    }

    [Fact]
    public void ModeContext_すべて設定できる()
    {
        var ctx = new ModeContext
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
        Assert.Same(NullLogger.Instance, ctx.Logger);
        Assert.Null(ctx.Dispatcher);
        Assert.Null(ctx.Dialogs);
        Assert.Null(ctx.Settings);
        Assert.Null(ctx.Status);
        Assert.Null(ctx.Navigator);
        Assert.Null(ctx.AudioOutput);
        Assert.Null(ctx.AudioInput);
        Assert.Null(ctx.MidiInput);
        Assert.Null(ctx.SynthesizerFactory);
        Assert.Null(ctx.PlaylistSink);
    }
}
