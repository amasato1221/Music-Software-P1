using MusicSoftware.Sequencer.Export;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>SampleRateConverter（48kHz → 44.1kHz の変換、Issue #179）のテスト。</summary>
public sealed class SampleRateConverterTests
{
    /// <summary>まとめて変換して全部返す。</summary>
    private static float[] Convert(SampleRateConverter c, float[] input, int chunkFrames)
    {
        var output = new List<float>();
        Action<Span<float>> sink = block => output.AddRange(block.ToArray());
        int step = chunkFrames * 2;
        for (int pos = 0; pos < input.Length; pos += step)
        {
            c.Process(input.AsSpan(pos, Math.Min(step, input.Length - pos)), sink);
        }

        c.Flush(sink);
        return output.ToArray();
    }

    /// <summary>ステレオの正弦波（左右同じ）。</summary>
    private static float[] Sine(double hz, int rate, int frames, float amplitude = 0.5f)
    {
        var data = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            float v = (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / rate));
            data[i * 2] = v;
            data[(i * 2) + 1] = v;
        }

        return data;
    }

    /// <summary>真ん中あたり（端の影響がないところ）の振幅。</summary>
    private static double Peak(float[] data, int fromFrame, int toFrame)
    {
        double peak = 0;
        for (int i = fromFrame; i < toFrame; i++)
        {
            peak = Math.Max(peak, Math.Abs(data[i * 2]));
        }

        return peak;
    }

    [Fact]
    public void 作成_引数の範囲()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SampleRateConverter(0, 44100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SampleRateConverter(48000, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SampleRateConverter(48000, 44100, 0));
        var c = new SampleRateConverter(48000, 44100);
        Assert.Equal((48000, 44100, false), (c.InputRate, c.OutputRate, c.IsPassThrough));
        Assert.True(new SampleRateConverter(48000, 48000).IsPassThrough);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, 0)]
    [InlineData(96000, 88200)]   // ちょうど割り切れる
    [InlineData(1, 1)]           // 切り上げ
    [InlineData(161, 148)]       // 161×147/160＝147.9… → 148
    [InlineData(160, 147)]
    public void 出力のフレーム数(long input, long expected) => Assert.Equal(expected, SampleRateConverter.OutputFrames(input, 48000, 44100));

    [Fact]
    public void 同じ周波数ならそのまま渡す()
    {
        var c = new SampleRateConverter(48000, 48000);
        float[] input = Sine(440, 48000, 1000);
        float[] output = Convert(c, input, 300);
        Assert.Equal(input, output);

        // 空を渡しても何も出さない
        int calls = 0;
        new SampleRateConverter(48000, 48000).Process(ReadOnlySpan<float>.Empty, _ => calls++);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void 長さは切り上げで_分けて渡しても同じ()
    {
        float[] input = Sine(1000, 48000, 48000 + 7);
        float[] whole = Convert(new SampleRateConverter(48000, 44100), input, input.Length / 2);
        float[] pieces = Convert(new SampleRateConverter(48000, 44100), input, 333);
        Assert.Equal(SampleRateConverter.OutputFrames(48007, 48000, 44100) * 2, whole.Length);
        Assert.Equal(whole, pieces);
    }

    [Fact]
    public void 一フレームずつ渡しても同じ_空も渡せる()
    {
        float[] input = Sine(3000, 48000, 2000);
        float[] whole = Convert(new SampleRateConverter(48000, 44100), input, 2000);
        var c = new SampleRateConverter(48000, 44100);
        var output = new List<float>();
        c.Process(ReadOnlySpan<float>.Empty, b => output.AddRange(b.ToArray()));
        float[] single = Convert(c, input, 1);
        Assert.Equal(whole, single);
    }

    [Fact]
    public void 直流は変わらない()
    {
        float[] input = Enumerable.Repeat(0.25f, 4800 * 2).ToArray();
        float[] output = Convert(new SampleRateConverter(48000, 44100), input, 1024);

        // 端（フィルターの長さ分）を除けば 0.25 のまま
        for (int i = 100; i < (output.Length / 2) - 100; i++)
        {
            Assert.Equal(0.25, output[i * 2], 4);
            Assert.Equal(0.25, output[(i * 2) + 1], 4);
        }
    }

    [Fact]
    public void 正弦波の高さと速さが保たれる()
    {
        float[] output = Convert(new SampleRateConverter(48000, 44100), Sine(1000, 48000, 48000), 4096);
        Assert.Equal(0.5, Peak(output, 1000, 40000), 2);

        // 同じ時刻の値が元の波と同じ（遅れがない）
        for (int i = 1000; i < 40000; i += 997)
        {
            double expected = 0.5 * Math.Sin(2 * Math.PI * 1000 * i / 44100.0);
            Assert.Equal(expected, output[i * 2], 2);
        }
    }

    [Fact]
    public void 新しい周波数で出せない高い音は消える()
    {
        // 23kHz は 44.1kHz では出せない（折り返しになる）ので、ほぼ消える
        float[] output = Convert(new SampleRateConverter(48000, 44100), Sine(23000, 48000, 48000), 4096);
        Assert.True(Peak(output, 1000, 40000) < 0.005);
    }

    [Fact]
    public void 左右は別々に変換する()
    {
        var input = new float[4800 * 2];
        for (int i = 0; i < 4800; i++)
        {
            input[i * 2] = 0.5f;
        }

        float[] output = Convert(new SampleRateConverter(48000, 44100), input, 512);
        Assert.Equal(0.5, output[2000 * 2], 4);
        Assert.Equal(0, output[(2000 * 2) + 1], 6);
    }

    [Fact]
    public void 一チャンネルでも変換できる()
    {
        var c = new SampleRateConverter(48000, 44100, 1);
        var output = new List<float>();
        c.Process(Enumerable.Repeat(0.5f, 4800).ToArray(), b => output.AddRange(b.ToArray()));
        c.Flush(b => output.AddRange(b.ToArray()));
        Assert.Equal(4410, output.Count);
        Assert.Equal(0.5, output[2000], 4);
    }

    [Fact]
    public void 使い方の誤り()
    {
        var c = new SampleRateConverter(48000, 44100);
        Assert.Throws<ArgumentNullException>(() => c.Process(new float[2], null!));
        Assert.Throws<ArgumentNullException>(() => c.Flush(null!));
        Assert.Throws<ArgumentException>(() => c.Process(new float[3], _ => { }));
        c.Flush(_ => { });
        c.Flush(_ => throw new InvalidOperationException("2回目は何も出さない"));
        Assert.Throws<InvalidOperationException>(() => c.Process(new float[2], _ => { }));

        // 同じ周波数でも Flush の後は渡せない（Flush は何も出さない）
        var same = new SampleRateConverter(44100, 44100);
        same.Flush(_ => throw new InvalidOperationException("出さない"));
        Assert.Throws<InvalidOperationException>(() => same.Process(new float[2], _ => { }));
    }

    [Fact]
    public void 何も渡さずに終えると何も出さない()
    {
        var c = new SampleRateConverter(48000, 44100);
        int frames = 0;
        c.Flush(b => frames += b.Length / 2);
        Assert.Equal(0, frames);
    }

    [Fact]
    public void 上げる変換もできる()
    {
        float[] output = Convert(new SampleRateConverter(44100, 48000), Sine(1000, 44100, 44100), 4096);
        Assert.Equal(48000 * 2, output.Length);
        Assert.Equal(0.5, Peak(output, 1000, 40000), 2);
    }

    [Fact]
    public void 係数と補助の関数()
    {
        Assert.Equal(1, SampleRateConverter.BesselI0(0), 12);
        Assert.Equal(2.2795853023, SampleRateConverter.BesselI0(2), 8);
        float[][] phases = SampleRateConverter.BuildPhases(147, 147.0 / 160);
        Assert.Equal(147, phases.Length);
        Assert.All(phases, p =>
        {
            Assert.Equal(SampleRateConverter.HalfTaps * 2, p.Length);
            Assert.Equal(1, p.Sum(v => (double)v), 5);
        });

        // 位相 0 は中心（k = HalfTaps − 1）が最大
        int center = Array.IndexOf(phases[0], phases[0].Max());
        Assert.Equal(SampleRateConverter.HalfTaps - 1, center);
    }
}
