using MusicSoftware.Audio.Dsp;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

public class FftTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(1024, true)]
    [InlineData(0, false)]
    [InlineData(-4, false)]
    [InlineData(6, false)]
    public void 二のべき乗の判定(int n, bool expected)
    {
        Assert.Equal(expected, Fft.IsPowerOfTwo(n));
    }

    [Fact]
    public void サイン波_そのビンにピークが立つ()
    {
        const int n = 64;
        var re = new float[n];
        var im = new float[n];
        for (int i = 0; i < n; i++)
        {
            re[i] = (float)Math.Sin(2 * Math.PI * 5 * i / n);
        }

        Fft.Transform(re, im);
        double mag5 = Math.Sqrt(re[5] * re[5] + im[5] * im[5]);
        Assert.Equal(n / 2.0, mag5, 3);
        double mag3 = Math.Sqrt(re[3] * re[3] + im[3] * im[3]);
        Assert.True(mag3 < 1e-3);
    }

    [Fact]
    public void 直流_0番目のビンに合計()
    {
        var re = new float[] { 1, 1, 1, 1 };
        var im = new float[4];
        Fft.Transform(re, im);
        Assert.Equal(4, re[0], 5);
        Assert.Equal(0, re[1], 5);
    }

    /// <summary>判定「長さが違う || 2のべき乗でない」の条件網羅。</summary>
    [Theory]
    [InlineData(4, 8)]   // 長さが違う
    [InlineData(6, 6)]   // 2のべき乗でない
    public void 長さ不正_例外(int reLen, int imLen)
    {
        Assert.Throws<ArgumentException>(() => Fft.Transform(new float[reLen], new float[imLen]));
    }

    [Fact]
    public void null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => Fft.Transform(null!, new float[4]));
        Assert.Throws<ArgumentNullException>(() => Fft.Transform(new float[4], null!));
    }
}

public class SpectrumAnalyzerTests
{
    [Fact]
    public void サイン波1kHz_1kHz付近の棒が最大()
    {
        var a = new SpectrumAnalyzer(2048, 32);
        var samples = new float[2048];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = (float)Math.Sin(2 * Math.PI * 1000 * i / 48000.0);
        }

        float[] bars = a.ComputeBars(samples, 48000);
        Assert.Equal(32, bars.Length);
        int max = Array.IndexOf(bars, bars.Max());
        // 20Hz～20kHz を32本に対数で分けたとき、1kHz は 18 本目付近
        Assert.InRange(max, 16, 19);
        Assert.All(bars, b => Assert.InRange(b, 0f, 1f));
        Assert.Equal(2048, a.FftSize);
        Assert.Equal(32, a.BarCount);
    }

    [Fact]
    public void 無音や短い入力_すべて0()
    {
        var a = new SpectrumAnalyzer(256, 8);
        Assert.All(a.ComputeBars(new float[10], 8000), b => Assert.Equal(0f, b));
    }

    [Fact]
    public void 既定値で作成できる()
    {
        Assert.Equal(2048, new SpectrumAnalyzer().FftSize);
    }

    [Fact]
    public void 引数不正_例外()
    {
        Assert.Throws<ArgumentException>(() => new SpectrumAnalyzer(1000, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpectrumAnalyzer(256, 0));
        var a = new SpectrumAnalyzer(256, 8);
        Assert.Throws<ArgumentNullException>(() => a.ComputeBars(null!, 48000));
        Assert.Throws<ArgumentOutOfRangeException>(() => a.ComputeBars(new float[4], 0));
    }
}

public class BiQuadFilterTests
{
    /// <summary>指定の周波数のサイン波を通したときの振幅（後半の最大値）。</summary>
    private static double Gain(BiQuadFilter f, double freq, int sampleRate = 48000)
    {
        double max = 0;
        int n = sampleRate / 2;
        for (int i = 0; i < n; i++)
        {
            float y = f.Transform((float)Math.Sin(2 * Math.PI * freq * i / sampleRate));
            if (i > n / 2)
            {
                max = Math.Max(max, Math.Abs(y));
            }
        }

        return max;
    }

    [Fact]
    public void ローパス_低域は通し高域は削る()
    {
        Assert.InRange(Gain(new BiQuadFilter(BiQuadType.LowPass, 48000, 1000, 0.707), 100), 0.95, 1.05);
        Assert.True(Gain(new BiQuadFilter(BiQuadType.LowPass, 48000, 1000, 0.707), 10000) < 0.05);
    }

    [Fact]
    public void ハイパス_高域は通し低域は削る()
    {
        Assert.InRange(Gain(new BiQuadFilter(BiQuadType.HighPass, 48000, 1000, 0.707), 10000), 0.95, 1.05);
        Assert.True(Gain(new BiQuadFilter(BiQuadType.HighPass, 48000, 1000, 0.707), 100) < 0.05);
    }

    [Fact]
    public void バンドパス_中心だけ通す()
    {
        Assert.InRange(Gain(new BiQuadFilter(BiQuadType.BandPass, 48000, 1000, 2), 1000), 0.9, 1.05);
        Assert.True(Gain(new BiQuadFilter(BiQuadType.BandPass, 48000, 1000, 2), 100) < 0.1);
    }

    [Fact]
    public void ピーキング_中心をプラス6dB_離れた所はそのまま()
    {
        Assert.InRange(Gain(new BiQuadFilter(BiQuadType.Peaking, 48000, 1000, 1, 6), 1000), 1.9, 2.1);
        Assert.InRange(Gain(new BiQuadFilter(BiQuadType.Peaking, 48000, 1000, 1, 6), 50), 0.95, 1.1);
    }

    [Fact]
    public void ローシェルフ_低域をマイナス6dB()
    {
        Assert.InRange(Gain(new BiQuadFilter(BiQuadType.LowShelf, 48000, 500, 0.707, -6), 50), 0.45, 0.55);
        Assert.InRange(Gain(new BiQuadFilter(BiQuadType.LowShelf, 48000, 500, 0.707, -6), 10000), 0.95, 1.05);
    }

    [Fact]
    public void ハイシェルフ_高域をプラス6dB()
    {
        Assert.InRange(Gain(new BiQuadFilter(BiQuadType.HighShelf, 48000, 2000, 0.707, 6), 15000), 1.9, 2.1);
        Assert.InRange(Gain(new BiQuadFilter(BiQuadType.HighShelf, 48000, 2000, 0.707, 6), 50), 0.95, 1.05);
    }

    [Fact]
    public void ナイキスト以上の周波数_丸めて発散しない()
    {
        var f = new BiQuadFilter(BiQuadType.Peaking, 22050, 16000, 1, 12);
        Assert.False(double.IsNaN(Gain(f, 1000, 22050)));
    }

    [Fact]
    public void 設定し直す_種類が変わる_リセットで状態が消える()
    {
        var f = new BiQuadFilter(BiQuadType.LowPass, 48000, 1000, 0.707);
        f.Configure(BiQuadType.HighPass, 48000, 1000, 0.707);
        Assert.Equal(BiQuadType.HighPass, f.Type);
        f.Transform(1);
        f.Reset();
        Assert.Equal(0f, f.Transform(0));
    }

    /// <summary>判定「frequency &lt;= 0 || q &lt;= 0」の条件網羅と、サンプリング周波数・種類の不正。</summary>
    [Theory]
    [InlineData(0, 1000, 1)]
    [InlineData(48000, 0, 1)]
    [InlineData(48000, 1000, 0)]
    public void 引数不正_例外(int sr, double freq, double q)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BiQuadFilter(BiQuadType.LowPass, sr, freq, q));
    }

    [Fact]
    public void 種類が不正_例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BiQuadFilter((BiQuadType)99, 48000, 1000, 1));
    }
}

public class SampleTapTests
{
    [Fact]
    public void ステレオ_モノラルに混ぜて一定数ごとに通知_音は素通し()
    {
        var source = new ConstantSource(48000, 2, 0.5f);
        var tap = new SampleTap(source, 4);
        var blocks = new List<float[]>();
        tap.BlockReady += (_, b) => blocks.Add(b);
        var buffer = new float[20]; // 10フレーム → 2ブロック
        Assert.Equal(20, tap.Read(buffer));
        Assert.All(buffer, v => Assert.Equal(0.5f, v));
        Assert.Equal(2, blocks.Count);
        Assert.All(blocks[0], v => Assert.Equal(0.5f, v));
        Assert.NotSame(blocks[0], blocks[1]);
        Assert.Same(source.WaveFormat, tap.WaveFormat);
    }

    [Fact]
    public void 購読者なし_例外にならない()
    {
        var tap = new SampleTap(new ConstantSource(48000, 1, 0.1f), 2);
        Assert.Equal(8, tap.Read(new float[8]));
    }

    [Fact]
    public void 引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SampleTap(null!, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SampleTap(new ConstantSource(48000, 1, 0), 0));
    }
}

public class LevelMeterTests
{
    [Theory]
    [InlineData(1.0, 0f)]
    [InlineData(0.5, -6.02f)]
    [InlineData(0.0, -60f)]
    [InlineData(-1.0, -60f)]
    [InlineData(0.00001, -60f)]   // -100dB は下限に丸める
    public void 振幅をdBに(double amp, float expected)
    {
        Assert.Equal(expected, LevelMeter.ToDb(amp), 2);
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(-60f, 0f)]
    [InlineData(-30f, 0.5f)]
    [InlineData(6f, 1f)]
    [InlineData(-90f, 0f)]
    public void dBを割合に(float db, float expected)
    {
        Assert.Equal(expected, LevelMeter.ToRatio(db), 3);
    }

    [Fact]
    public void チャンネルごとにピークとRMS()
    {
        float[] samples = { 0.5f, 0.1f, -0.5f, -0.1f };
        LevelReading[] r = LevelMeter.Measure(samples, 2);
        Assert.Equal(-6.02f, r[0].PeakDb, 2);
        Assert.Equal(-6.02f, r[0].RmsDb, 2);
        Assert.Equal(-20f, r[1].PeakDb, 2);
        Assert.Equal(LevelMeter.ToRatio(r[0].PeakDb), r[0].PeakRatio);
        Assert.Equal(LevelMeter.ToRatio(r[0].RmsDb), r[0].RmsRatio);
    }

    [Fact]
    public void 空の入力_下限値()
    {
        LevelReading[] r = LevelMeter.Measure(ReadOnlySpan<float>.Empty, 1);
        Assert.Equal(-60f, r[0].PeakDb);
        Assert.Equal(-60f, r[0].RmsDb);
    }

    [Fact]
    public void チャンネル数不正_例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LevelMeter.Measure(new float[2], 0));
    }
}

public class SampleConverterTests
{
    [Fact]
    public void Float32()
    {
        byte[] bytes = BitConverter.GetBytes(0.25f).Concat(BitConverter.GetBytes(-1f)).ToArray();
        var dest = new float[2];
        Assert.Equal(2, SampleConverter.ToFloat(bytes, WaveFormat.CreateIeeeFloatWaveFormat(48000, 1), dest));
        Assert.Equal(new[] { 0.25f, -1f }, dest);
    }

    [Fact]
    public void Pcm16()
    {
        byte[] bytes = BitConverter.GetBytes((short)16384).Concat(BitConverter.GetBytes(short.MinValue)).ToArray();
        var dest = new float[2];
        SampleConverter.ToFloat(bytes, new WaveFormat(48000, 16, 1), dest);
        Assert.Equal(new[] { 0.5f, -1f }, dest);
    }

    [Fact]
    public void Pcm24()
    {
        byte[] bytes = { 0x00, 0x00, 0x40, 0x00, 0x00, 0x80 }; // +0.5, -1.0
        var dest = new float[2];
        SampleConverter.ToFloat(bytes, new WaveFormat(48000, 24, 1), dest);
        Assert.Equal(new[] { 0.5f, -1f }, dest);
    }

    [Fact]
    public void Pcm32()
    {
        byte[] bytes = BitConverter.GetBytes(1 << 30);
        var dest = new float[1];
        SampleConverter.ToFloat(bytes, new WaveFormat(48000, 32, 1), dest);
        Assert.Equal(0.5f, dest[0]);
    }

    private static readonly Guid PcmSubFormat = new("00000001-0000-0010-8000-00aa00389b71");
    private static readonly Guid FloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    /// <summary>
    /// 判定「IeeeFloat || (Extensible &amp;&amp; 32bit &amp;&amp; サブ形式が float)」の組み合わせ。
    /// 先頭の IeeeFloat が真の場合は Float32 のテストで確認済み。
    /// </summary>
    [Theory]
    [InlineData(32, true, 0.25f)]      // Extensible・32bit・float → float として読む
    [InlineData(32, false, 0.5f)]      // Extensible・32bit・PCM → 整数として読む
    [InlineData(16, false, 0.5f)]      // Extensible・16bit → 整数として読む（後ろの条件は評価されない）
    public void Extensible形式(int bits, bool isFloat, float expected)
    {
        var format = new WaveFormatExtensible(48000, bits, 1, isFloat ? FloatSubFormat : PcmSubFormat, bits, 4);
        byte[] bytes = isFloat ? BitConverter.GetBytes(0.25f)
            : bits == 16 ? BitConverter.GetBytes((short)16384)
            : BitConverter.GetBytes(1 << 30);
        var dest = new float[1];
        SampleConverter.ToFloat(bytes, format, dest);
        Assert.Equal(expected, dest[0], 4);
    }

    [Fact]
    public void Extensible形式_32bitでWaveFormatExtensible以外_整数として読む()
    {
        // エンコードが Extensible でも、クラスが WaveFormatExtensible でない場合
        WaveFormat format = WaveFormat.CreateCustomFormat(WaveFormatEncoding.Extensible, 48000, 1, 192000, 4, 32);
        var dest = new float[1];
        SampleConverter.ToFloat(BitConverter.GetBytes(1 << 30), format, dest);
        Assert.Equal(0.5f, dest[0]);
    }

    [Fact]
    public void 出力先が短い_入るぶんだけ()
    {
        var dest = new float[1];
        Assert.Equal(1, SampleConverter.ToFloat(new byte[8], WaveFormat.CreateIeeeFloatWaveFormat(48000, 1), dest));
    }

    [Fact]
    public void 対応していない形式_例外()
    {
        Assert.Throws<NotSupportedException>(() => SampleConverter.ToFloat(new byte[2], new WaveFormat(8000, 8, 1), new float[2]));
        Assert.Throws<NotSupportedException>(() => SampleConverter.ToFloat(new byte[2], WaveFormat.CreateCustomFormat(WaveFormatEncoding.Pcm, 8000, 1, 8000, 1, 4), new float[2]));
        Assert.Throws<NotSupportedException>(() => SampleConverter.ToFloat(new byte[8], WaveFormat.CreateCustomFormat(WaveFormatEncoding.IeeeFloat, 8000, 1, 64000, 8, 64), new float[2]));
        Assert.Throws<ArgumentNullException>(() => SampleConverter.ToFloat(new byte[2], null!, new float[2]));
    }
}
