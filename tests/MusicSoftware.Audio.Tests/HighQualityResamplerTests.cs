using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Mixing;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>
/// 高音質のサンプリング周波数変換（Issue #129：パート分離で音がこもる）のテスト。
/// 判定ごとの真偽は docs/tests/共通基盤_テスト仕様書.md の該当節の表を参照。
/// </summary>
public class HighQualityResamplerTests
{
    /// <summary>決まった配列を返す音。chunk を指定すると1回にその数までしか返さない（途中で少なく返す読み出し）。</summary>
    private sealed class ArraySource(float[] samples, int sampleRate, int channels, int chunk = int.MaxValue) : ISampleProvider
    {
        private int _position;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);

        public int Read(Span<float> buffer)
        {
            int n = Math.Min(Math.Min(buffer.Length, chunk), samples.Length - _position);
            samples.AsSpan(_position, n).CopyTo(buffer);
            _position += n;
            return n;
        }
    }

    /// <summary>16bit 整数の音（浮動小数点以外の拒否の確認用）。</summary>
    private sealed class Pcm16Source : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = new(44100, 16, 2);

        public int Read(Span<float> buffer) => 0;
    }

    private static float[] Sine(int sampleRate, double frequency, int frames, int channels = 1, double amplitude = 0.5)
    {
        var data = new float[frames * channels];
        for (int f = 0; f < frames; f++)
        {
            for (int c = 0; c < channels; c++)
            {
                data[f * channels + c] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * (c + 1) * f / sampleRate));
            }
        }

        return data;
    }

    /// <summary>最後まで読む（1回に読む量を指定）。</summary>
    private static float[] ReadAll(ISampleProvider provider, int bufferSamples = 4096)
    {
        var result = new List<float>();
        var buffer = new float[bufferSamples];
        int read;
        while ((read = provider.Read(buffer)) > 0)
        {
            result.AddRange(buffer.AsSpan(0, read).ToArray());
        }

        return result.ToArray();
    }

    /// <summary>真ん中あたり（端の影響がない区間）の、1チャンネル分の実効値を dB（振幅 0.5 のサイン波を 0dB）で返す。</summary>
    private static double LevelDb(float[] data, int channels, int channel, int sampleRate)
    {
        int frames = data.Length / channels;
        int from = sampleRate / 4;
        int to = frames - sampleRate / 4;
        double sum = 0;
        for (int f = from; f < to; f++)
        {
            double v = data[f * channels + channel];
            sum += v * v;
        }

        double rms = Math.Sqrt(sum / (to - from));
        return 20 * Math.Log10(rms / (0.5 / Math.Sqrt(2)));
    }

    // ---- 作成（命令・判定条件：null／周波数 0 以下／浮動小数点以外／正常） ----

    [Fact]
    public void 作成_元の音がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new HighQualityResampler(null!, 48000));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void 作成_周波数が0以下_例外(int rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HighQualityResampler(new ConstantSource(44100, 2, 0), rate));
    }

    [Fact]
    public void 作成_浮動小数点以外_例外()
    {
        Assert.Throws<ArgumentException>(() => new HighQualityResampler(new Pcm16Source(), 48000));
    }

    [Theory]
    [InlineData(44100, 48000, 2)]
    [InlineData(48000, 44100, 1)]
    public void 作成_形式は変換後の周波数で元のチャンネル数(int from, int to, int channels)
    {
        var r = new HighQualityResampler(new ConstantSource(from, channels, 0), to);
        Assert.Equal(to, r.WaveFormat.SampleRate);
        Assert.Equal(channels, r.WaveFormat.Channels);
        Assert.Equal(WaveFormatEncoding.IeeeFloat, r.WaveFormat.Encoding);
    }

    // ---- 音質（こもらないこと） ----

    /// <summary>可聴域の高い方まで平ら（旧 WDL 既定では 16kHz が約 -11dB だった）。</summary>
    [Theory]
    [InlineData(44100, 48000, 1000)]
    [InlineData(44100, 48000, 12000)]
    [InlineData(44100, 48000, 16000)]
    [InlineData(44100, 48000, 19000)]
    [InlineData(48000, 44100, 1000)]
    [InlineData(48000, 44100, 12000)]
    [InlineData(48000, 44100, 16000)]
    [InlineData(48000, 44100, 19000)]
    public void 音質_高音が削れない(int from, int to, double frequency)
    {
        var r = new HighQualityResampler(new ArraySource(Sine(from, frequency, from), from, 1), to);
        double db = LevelDb(ReadAll(r), 1, 0, to);
        Assert.InRange(db, -0.2, 0.2);
    }

    /// <summary>変換後に表せない高さの音は消える（折り返して別の高さの雑音にならない）。</summary>
    [Fact]
    public void 音質_変換後のナイキストを超える音は折り返さない()
    {
        var r = new HighQualityResampler(new ArraySource(Sine(48000, 23000, 48000), 48000, 1), 44100);
        double db = LevelDb(ReadAll(r), 1, 0, 44100);
        Assert.True(db < -60, $"{db:F1} dB");
    }

    /// <summary>ステレオは左右を別々に変換する（混ざらない）。右は左の2倍の高さ。</summary>
    [Fact]
    public void ステレオ_左右が混ざらない()
    {
        var r = new HighQualityResampler(new ArraySource(Sine(44100, 5000, 44100, channels: 2), 44100, 2), 48000);
        float[] output = ReadAll(r);
        Assert.InRange(LevelDb(output, 2, 0, 48000), -0.2, 0.2);
        Assert.InRange(LevelDb(output, 2, 1, 48000), -0.2, 0.2);

        // 左と右の相関はほぼ 0（周波数が違う）
        double dot = 0;
        for (int f = 0; f < output.Length / 2; f++)
        {
            dot += output[f * 2] * output[f * 2 + 1];
        }

        Assert.True(Math.Abs(dot / (output.Length / 2)) < 1e-3);
    }

    /// <summary>時間のずれがない（パート分離の出力と原曲・他パートの位置がそろう）。</summary>
    [Theory]
    [InlineData(44100, 48000)]
    [InlineData(48000, 44100)]
    public void 時間_ずれない(int from, int to)
    {
        var input = new float[from / 2];
        input[1000] = 1f;
        float[] output = ReadAll(new HighQualityResampler(new ArraySource(input, from, 1), to));
        int peak = 0;
        for (int i = 1; i < output.Length; i++)
        {
            if (Math.Abs(output[i]) > Math.Abs(output[peak]))
            {
                peak = i;
            }
        }

        Assert.InRange(peak, (int)Math.Floor(1000.0 * to / from) - 1, (int)Math.Ceiling(1000.0 * to / from) + 1);
    }

    // ---- 長さ・終わりの処理（判定：終わった後か／要求が0か／読み出しが足りないか） ----

    /// <summary>出力の長さは元の長さ×比（切り上げ）。最後の部分も出し切る。読む単位を変えても同じ。</summary>
    [Theory]
    [InlineData(44100, 48000, 44100, 4096)]
    [InlineData(48000, 44100, 48000, 4096)]
    [InlineData(44100, 48000, 1000, 256)]
    [InlineData(44100, 48000, 1, 4096)]
    [InlineData(48000, 44100, 12345, 100)]
    public void 長さ_元の長さに比をかけた分だけ出す(int from, int to, int frames, int bufferSamples)
    {
        var r = new HighQualityResampler(new ArraySource(Sine(from, 440, frames), from, 1), to);
        float[] output = ReadAll(r, bufferSamples);
        Assert.Equal((int)Math.Ceiling(frames * (double)to / from), output.Length);
    }

    /// <summary>最後まで、元の音の終わりの手前の音も削れていない（最後の部分の押し出し）。</summary>
    [Fact]
    public void 長さ_最後の部分も音がある()
    {
        var r = new HighQualityResampler(new ArraySource(Sine(44100, 1000, 4410), 44100, 1), 48000);
        float[] output = ReadAll(r);
        float lastPeak = 0;
        for (int i = output.Length - 100; i < output.Length - 30; i++)
        {
            lastPeak = Math.Max(lastPeak, Math.Abs(output[i]));
        }

        Assert.True(lastPeak > 0.3f, $"{lastPeak}");
    }

    [Fact]
    public void 長さ_元の音が空なら0()
    {
        var r = new HighQualityResampler(new ArraySource([], 44100, 2), 48000);
        Assert.Empty(ReadAll(r));
        Assert.Equal(0, r.Read(new float[100]));
    }

    /// <summary>元の音が1回に少しずつしか返さなくても、続けて読んで足りない分を作らない（途中で終わり扱いにしない）。</summary>
    [Fact]
    public void 読み出し_少しずつ返す元の音でも途中で終わらない()
    {
        float[] input = Sine(44100, 440, 10000, channels: 2);
        var r = new HighQualityResampler(new ArraySource(input, 44100, 2, chunk: 7), 48000);
        var buffer = new float[2000];
        Assert.Equal(2000, r.Read(buffer));   // 1回目は要求どおり全部
        float[] rest = ReadAll(r);
        Assert.Equal((int)Math.Ceiling(10000 * 48000.0 / 44100) * 2, 2000 + rest.Length);
    }

    /// <summary>終わった後に何度読んでも 0。</summary>
    [Fact]
    public void 読み出し_終わった後は0()
    {
        var r = new HighQualityResampler(new ArraySource(Sine(44100, 440, 100), 44100, 1), 48000);
        ReadAll(r);
        Assert.Equal(0, r.Read(new float[64]));
        Assert.Equal(0, r.Read(new float[64]));
    }

    /// <summary>チャンネル数より小さい読み出し（1フレームに満たない）は 0 を返し、元の音を読まない。</summary>
    [Fact]
    public void 読み出し_1フレームに満たない要求は0()
    {
        var source = new ArraySource(Sine(44100, 440, 100, channels: 2), 44100, 2);
        var r = new HighQualityResampler(source, 48000);
        Assert.Equal(0, r.Read(new float[1]));
        Assert.Equal((int)Math.Ceiling(100 * 48000.0 / 44100) * 2, ReadAll(r).Length);
    }

    /// <summary>終わっていない元の音（ミキサーの音源のように無限に返す）は、要求どおり埋め続ける。</summary>
    [Fact]
    public void 読み出し_無限の音は毎回要求どおり()
    {
        var r = new HighQualityResampler(new ConstantSource(44100, 2, 0.25f), 48000);
        var buffer = new float[960];
        for (int i = 0; i < 50; i++)
        {
            Assert.Equal(960, r.Read(buffer));
        }

        Assert.InRange(buffer[500], 0.249f, 0.251f);   // 直流がそのまま通る
    }

    // ---- 使う側（共通ミキサー） ----

    [Fact]
    public void ミキサー_周波数が違うと高音質の変換を使う()
    {
        Assert.IsType<HighQualityResampler>(AudioMixer.Adapt(new ConstantSource(44100, 2, 0)));
    }

    /// <summary>ミキサーを通しても 16kHz がこもらない（Issue #129 の症状の再現と確認）。</summary>
    [Fact]
    public void ミキサー_44100Hzの16kHzが削れない()
    {
        var mixer = new AudioMixer();
        mixer.AddSource(new ArraySource(Sine(44100, 16000, 44100 * 2, channels: 1), 44100, 1), "テスト");
        var output = new float[48000 * 2];
        mixer.Read(output);
        Assert.InRange(LevelDb(output, 2, 0, 48000), -0.2, 0.2);
    }
}
