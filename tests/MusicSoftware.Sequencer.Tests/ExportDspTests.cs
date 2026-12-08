using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>書き出しの部品（形式・PCM・ディザ・フィルター・ラウドネス・コンプ・リミッター）のテスト。</summary>
public class ExportDspTests
{
    // ───── ExportOptions ─────

    [Theory]
    [InlineData(AudioFormat.Wav16, ".wav", 16, true, "WAV", "WAV 16bit")]
    [InlineData(AudioFormat.Wav24, ".wav", 24, false, "WAV", "WAV 24bit")]
    [InlineData(AudioFormat.Wav32Float, ".wav", 32, false, "WAV", "WAV 32bit 浮動小数")]
    [InlineData(AudioFormat.Aiff16, ".aiff", 16, true, "AIFF", "AIFF 16bit")]
    [InlineData(AudioFormat.Aiff24, ".aiff", 24, false, "AIFF", "AIFF 24bit")]
    [InlineData(AudioFormat.Mp3, ".mp3", 16, true, "MP3", "MP3")]
    public void 形式ごとの拡張子_ビット数_ディザ_フィルター_名前(AudioFormat format, string ext, int bits, bool dither, string filter, string label)
    {
        Assert.Equal(ext, ExportOptions.ExtensionOf(format));
        Assert.Equal(bits, ExportOptions.BitsOf(format));
        Assert.Equal(dither, ExportOptions.UsesDither(format));
        Assert.StartsWith(filter, ExportOptions.FilterOf(format));
        Assert.Equal(label, ExportOptions.LabelOf(format));
    }

    [Theory]
    [InlineData(MasteringCharacter.Balanced, "バランス")]
    [InlineData(MasteringCharacter.Clear, "クリア")]
    [InlineData(MasteringCharacter.Warm, "ウォーム")]
    [InlineData(MasteringCharacter.Punch, "パンチ")]
    public void キャラクターの名前(MasteringCharacter character, string label)
    {
        Assert.Equal(label, ExportOptions.LabelOf(character));
    }

    // ───── ディザ ─────

    [Fact]
    public void ディザ_1LSB以内の三角分布_種が同じなら同じ()
    {
        var a = new TpdfDither(1);
        var b = new TpdfDither(1);
        double lsb = 1.0 / short.MaxValue;
        double sum = 0;
        for (int i = 0; i < 10000; i++)
        {
            float x = a.NextNoise();
            Assert.Equal(x, b.NextNoise());
            Assert.InRange(x, -lsb, lsb);
            sum += x;
        }

        Assert.InRange(sum / 10000, -lsb * 0.05, lsb * 0.05);
        Assert.InRange(new TpdfDither().NextNoise(), -lsb, lsb);
    }

    // ───── PCM ─────

    [Fact]
    public void PCM_16bit_24bit_浮動小数_範囲外は丸める()
    {
        var bytes = new byte[16];
        Assert.Equal(6, PcmWriter.Encode(new[] { 2f, -2f, 0f }, bytes, 16, false, null));
        Assert.Equal(new byte[] { 0xFF, 0x7F, 0x01, 0x80, 0, 0 }, bytes[..6]);
        Assert.Equal(6, PcmWriter.Encode(new[] { 1f, -1f }, bytes, 24, false, null));
        Assert.Equal(new byte[] { 0xFF, 0xFF, 0x7F, 0x01, 0x00, 0x80 }, bytes[..6]);
        Assert.Equal(8, PcmWriter.Encode(new[] { 0.5f, -3f }, bytes, 32, true, null));
        Assert.Equal(0.5f, BitConverter.ToSingle(bytes, 0));
        Assert.Equal(-3f, BitConverter.ToSingle(bytes, 4));
    }

    [Fact]
    public void PCM_ディザは結果を1LSBまで揺らす()
    {
        var bytes = new byte[2000];
        var samples = Enumerable.Repeat(0.25f, 1000).ToArray();
        PcmWriter.Encode(samples, bytes, 16, false, new TpdfDither(3));
        var values = Enumerable.Range(0, 1000).Select(i => (int)BitConverter.ToInt16(bytes, i * 2)).ToList();
        int center = (int)Math.Round(0.25 * short.MaxValue);
        Assert.All(values, v => Assert.InRange(v, center - 1, center + 1));
        Assert.True(values.Distinct().Count() > 1);
    }

    [Theory]
    [InlineData(AudioFormat.Wav16, 16, WaveFormatEncoding.Pcm)]
    [InlineData(AudioFormat.Wav24, 24, WaveFormatEncoding.Pcm)]
    [InlineData(AudioFormat.Wav32Float, 32, WaveFormatEncoding.IeeeFloat)]
    [InlineData(AudioFormat.Mp3, 16, WaveFormatEncoding.Pcm)]
    public void PCM_WAVに書いて読み戻せる_ストリームは閉じない(AudioFormat format, int bits, WaveFormatEncoding encoding)
    {
        var ms = new MemoryStream();
        using (var writer = new PcmWriter(ms, format, 48000, new TpdfDither(1)))
        {
            writer.Write(new[] { 0.5f, -0.5f, 0.25f, -0.25f });
            Assert.Equal(2, writer.FramesWritten);
        }

        Assert.True(ms.CanRead);
        ms.Position = 0;
        using var reader = new WaveFileReader(ms);
        Assert.Equal(bits, reader.WaveFormat.BitsPerSample);
        Assert.Equal(encoding, reader.WaveFormat.Encoding);
        Assert.Equal(48000, reader.WaveFormat.SampleRate);
        var buffer = new float[4];
        reader.ToSampleProvider().Read(buffer.AsSpan());
        Assert.Equal(0.5f, buffer[0], 3);
        Assert.Equal(-0.25f, buffer[3], 3);
    }

    [Theory]
    [InlineData(AudioFormat.Aiff16, 16)]
    [InlineData(AudioFormat.Aiff24, 24)]
    public void PCM_AIFFに書いて読み戻せる_ストリームは閉じない(AudioFormat format, int bits)
    {
        var ms = new MemoryStream();
        using (var writer = new PcmWriter(ms, format, 48000, null))
        {
            writer.Write(new[] { 0.5f, -0.5f, 0.25f, -0.25f });
            writer.Write(new[] { 0.1f, 0.2f });
        }

        Assert.True(ms.CanRead);
        ms.Position = 0;
        using var reader = new AiffFileReader(ms);
        Assert.Equal(bits, reader.WaveFormat.BitsPerSample);
        var buffer = new float[6];
        reader.ToSampleProvider().Read(buffer.AsSpan());
        Assert.Equal(0.5f, buffer[0], 3);
        Assert.Equal(-0.5f, buffer[1], 3);
        Assert.Equal(0.2f, buffer[5], 3);
    }

    [Fact]
    public void PCM_閉じない包みは中のストリームへそのまま渡す()
    {
        var inner = new MemoryStream();
        var wrap = new PcmWriter.NonClosingStream(inner);
        Assert.True(wrap.CanRead);
        Assert.True(wrap.CanSeek);
        Assert.True(wrap.CanWrite);
        wrap.Write(new byte[] { 1, 2, 3 }, 0, 3);
        Assert.Equal(3, wrap.Length);
        wrap.Position = 1;
        Assert.Equal(1, wrap.Position);
        var buf = new byte[2];
        Assert.Equal(2, wrap.Read(buf, 0, 2));
        Assert.Equal(new byte[] { 2, 3 }, buf);
        Assert.Equal(0, wrap.Seek(0, SeekOrigin.Begin));
        wrap.SetLength(2);
        wrap.Flush();
        wrap.Dispose();
        Assert.Equal(2, inner.Length);
        Assert.True(inner.CanRead);
    }

    [Fact]
    public void PCM_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PcmWriter(null!, AudioFormat.Wav16, 48000, null));
    }

    // ───── フィルター ─────

    private static double Rms(Biquad filter, double freq, int rate = 48000)
    {
        double sum = 0;
        int n = rate;
        for (int i = 0; i < n; i++)
        {
            double y = filter.Process(Math.Sin(2 * Math.PI * freq * i / rate));
            if (i >= n / 2)
            {
                sum += y * y;
            }
        }

        return Math.Sqrt(sum / (n / 2)) * Math.Sqrt(2);
    }

    private static double Db(double x) => 20 * Math.Log10(x);

    [Fact]
    public void フィルター_ローパスとハイパス()
    {
        Assert.InRange(Db(Rms(Biquad.LowPass(48000, 250), 50)), -0.5, 0.1);
        Assert.InRange(Db(Rms(Biquad.LowPass(48000, 250), 5000)), -60, -40);
        Assert.InRange(Db(Rms(Biquad.HighPass(48000, 4000), 15000)), -0.5, 0.1);
        Assert.InRange(Db(Rms(Biquad.HighPass(48000, 4000), 200)), -70, -40);

        // ナイキストを超える周波数は丸める（例外にならない）
        Assert.True(double.IsFinite(Rms(Biquad.LowPass(48000, 30000), 1000)));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(-3)]
    [InlineData(0)]
    public void フィルター_シェルフは端で指定の増減(double gain)
    {
        Assert.InRange(Db(Rms(Biquad.LowShelf(48000, 200, gain), 20)), gain - 0.3, gain + 0.3);
        Assert.InRange(Db(Rms(Biquad.LowShelf(48000, 200, gain), 10000)), -0.2, 0.2);
        Assert.InRange(Db(Rms(Biquad.HighShelf(48000, 5000, gain), 20000)), gain - 0.4, gain + 0.4);
        Assert.InRange(Db(Rms(Biquad.HighShelf(48000, 5000, gain), 100)), -0.2, 0.2);
    }

    [Fact]
    public void フィルター_K特性は1kHzでほぼ0dB_高域で約4dB_超低域は下がる()
    {
        double K(double f)
        {
            var shelf = Biquad.KWeightingShelf(48000);
            var hp = Biquad.KWeightingHighPass(48000);
            double sum = 0;
            for (int i = 0; i < 48000; i++)
            {
                double y = hp.Process(shelf.Process(Math.Sin(2 * Math.PI * f * i / 48000)));
                if (i >= 24000)
                {
                    sum += y * y;
                }
            }

            return Db(Math.Sqrt(sum / 24000) * Math.Sqrt(2));
        }

        Assert.InRange(K(1000), 0.4, 0.9);
        Assert.InRange(K(10000), 3.5, 4.5);
        Assert.InRange(K(20), -16, -6);
    }

    // ───── ラウドネス ─────

    [Fact]
    public void ラウドネス_1kHzの正弦波_振幅0点1はおよそマイナス20LUFS()
    {
        var meter = new LoudnessMeter(48000);
        meter.Add(Signals.Sine(997, 0.1, 3));
        AudioAnalysis a = meter.GetResult();
        Assert.InRange(a.IntegratedLufs, -20.2, -19.8);
        Assert.InRange(a.PeakDb, -20.1, -19.9);
        Assert.False(a.IsSilent);
        Assert.Equal(144000, meter.Frames);
    }

    [Fact]
    public void ラウドネス_無音や短すぎる音は無音扱い()
    {
        var meter = new LoudnessMeter(48000);
        meter.Add(new float[48000 * 2]);
        AudioAnalysis a = meter.GetResult();
        Assert.True(a.IsSilent);
        Assert.True(double.IsNegativeInfinity(a.PeakDb));
        Assert.Equal(0, a.LowMinusMidDb);
        Assert.Equal(0, a.HighMinusMidDb);

        var shortMeter = new LoudnessMeter(48000);
        shortMeter.Add(Signals.Sine(1000, 0.5, 0.3));
        Assert.True(shortMeter.GetResult().IsSilent);
    }

    [Fact]
    public void ラウドネス_相対ゲートで静かな部分を除く()
    {
        var meter = new LoudnessMeter(48000);
        meter.Add(Signals.Sine(997, 0.1, 3));
        meter.Add(Signals.Sine(997, 0.001, 3));
        Assert.InRange(meter.GetResult().IntegratedLufs, -20.3, -19.7);
    }

    [Fact]
    public void ラウドネス_帯域のバランス()
    {
        var low = new LoudnessMeter(48000);
        low.Add(Signals.Sine(80, 0.3, 1));
        Assert.True(low.GetResult().LowMinusMidDb > 10);

        var high = new LoudnessMeter(48000);
        high.Add(Signals.Sine(10000, 0.3, 1));
        Assert.True(high.GetResult().HighMinusMidDb > 10);

        var mid = new LoudnessMeter(48000);
        mid.Add(Signals.Sine(1000, 0.3, 1));
        Assert.True(mid.GetResult().LowMinusMidDb < -10);
        Assert.True(mid.GetResult().HighMinusMidDb < -10);
    }

    [Fact]
    public void ラウドネス_奇数個の端は無視_低すぎるサンプリング周波数は例外()
    {
        var meter = new LoudnessMeter(48000);
        meter.Add(new[] { 0.5f, 0.5f, 0.9f });
        Assert.Equal(1, meter.Frames);
        Assert.Equal(20 * Math.Log10(0.5), meter.GetResult().PeakDb, 5);
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessMeter(4000));
    }

    [Theory]
    [InlineData(1.0, 1.0, 0.0)]
    [InlineData(10.0, 1.0, 10.0)]
    [InlineData(0.0, 1.0, 0.0)]
    [InlineData(1.0, 0.0, 0.0)]
    [InlineData(0.0, 0.0, 0.0)]
    public void ラウドネス_比のdB_どちらかが0なら0(double energy, double reference, double expected)
    {
        Assert.Equal(expected, LoudnessMeter.RatioDb(energy, reference), 6);
    }

    [Fact]
    public void ラウドネス_dB変換()
    {
        Assert.Equal(0, LoudnessMeter.ToDb(1), 6);
        Assert.True(double.IsNegativeInfinity(LoudnessMeter.ToDb(0)));
        Assert.Equal(-0.691, LoudnessMeter.Loudness(1), 6);
        Assert.True(double.IsNegativeInfinity(LoudnessMeter.Loudness(0)));
    }

    // ───── コンプ ─────

    [Fact]
    public void コンプ_比率1以下は何もしない()
    {
        float[] data = Signals.Sine(1000, 0.9, 0.1);
        float[] copy = (float[])data.Clone();
        new Compressor(48000, -40, 1).Process(data);
        Assert.Equal(copy, data);
    }

    [Fact]
    public void コンプ_しきい値より小さい音は変えない_大きい音は縮める()
    {
        float[] quiet = Signals.Sine(1000, 0.05, 0.5);
        float[] quietCopy = (float[])quiet.Clone();
        var c1 = new Compressor(48000, -20, 4);
        c1.Process(quiet);
        Assert.Equal(quietCopy, quiet);
        Assert.Equal(0, c1.MaxReductionDb);

        // 0dBFS 近くの音を -20dB・4:1 で縮めると、およそ 15dB 下がる
        float[] loud = Signals.Sine(1000, 1, 0.5);
        var c2 = new Compressor(48000, -20, 4);
        c2.Process(loud);
        Assert.InRange(c2.MaxReductionDb, 14, 15.1);
        float peakEnd = loud[^9600..].Max(Math.Abs);
        Assert.InRange(20 * Math.Log10(peakEnd), -16, -13.5);

        // 無音（とても小さい値）でも例外にならない
        var silent = new float[200];
        new Compressor(48000, -20, 4).Process(silent);
        Assert.All(silent, v => Assert.Equal(0, v));
    }

    // ───── リミッター ─────

    [Fact]
    public void リミッター_上限を超えない_遅れの分を最後に出す()
    {
        var limiter = new Limiter(48000, -1);
        float ceiling = (float)Math.Pow(10, -1 / 20.0);
        Assert.Equal(ceiling, limiter.Ceiling, 6);
        Assert.Equal(239, limiter.Latency);
        float[] data = Signals.Sine(100, 2, 1);
        float[] input = (float[])data.Clone();
        limiter.Process(data);
        float[] tail = limiter.Flush();
        Assert.Equal(239 * 2, tail.Length);
        float[] all = data.Concat(tail).ToArray();
        Assert.All(all, v => Assert.InRange(v, -ceiling, ceiling));
        Assert.InRange(limiter.MaxReductionDb, 6.9, 7.1);

        // 頭の遅れは無音
        Assert.All(all[..(239 * 2)], v => Assert.Equal(0, v));
        Assert.Equal(input.Length + tail.Length, all.Length);
    }

    [Fact]
    public void リミッター_上限より小さい音は遅れるだけで変わらない()
    {
        var limiter = new Limiter(48000, -1);
        float[] data = Signals.Sine(1000, 0.5, 0.2);
        float[] input = (float[])data.Clone();
        limiter.Process(data);
        float[] all = data.Concat(limiter.Flush()).ToArray();
        int lat = limiter.Latency * 2;
        for (int i = 0; i < input.Length; i++)
        {
            Assert.Equal(input[i], all[i + lat], 6);
        }

        Assert.Equal(0, limiter.MaxReductionDb);
    }

    [Fact]
    public void リミッター_大きな音の後はリリースで戻る()
    {
        var limiter = new Limiter(48000, 0, lookaheadMs: 1, releaseMs: 10);
        var data = new float[48000 * 2];
        data[0] = 4f;
        data[1] = -4f;
        for (int i = 2; i < data.Length; i++)
        {
            data[i] = 0.5f;
        }

        limiter.Process(data);
        Assert.Equal(-1f, data.Skip(47 * 2).Take(4).Min(), 4);
        Assert.Equal(0.5f, data[^1], 4);
    }

    [Fact]
    public void リミッター_先読み1フレームなら遅れなし()
    {
        var limiter = new Limiter(1000, 0, lookaheadMs: 0.5);
        Assert.Equal(0, limiter.Latency);
        var data = new[] { 0.5f, 0.25f, 3f, -3f };
        limiter.Process(data);
        Assert.Equal(0.5f, data[0]);
        Assert.Equal(1f, data[2], 5);
        Assert.Equal(-1f, data[3], 5);
        Assert.Empty(limiter.Flush());
    }
}
