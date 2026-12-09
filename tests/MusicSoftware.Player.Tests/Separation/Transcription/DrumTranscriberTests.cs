using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

public sealed class DrumTranscriberTests
{
    [Theory]
    [InlineData(120.0, 2)]
    [InlineData(95.0, 4)]
    public void 合成した8ビートの打点をすべて見つける(double tempo, int bars)
    {
        var (audio, expected) = DrumSynth.EightBeat(tempo, bars);
        IReadOnlyList<DrumHit> hits = DrumTranscriber.Transcribe(audio, DrumSynth.SampleRate, CancellationToken.None);

        Assert.Equal(expected.Count, hits.Count);
        foreach ((double seconds, int note) in expected)
        {
            Assert.Contains(hits, h => h.Note == note && Math.Abs(h.Seconds - seconds) < 0.015);
        }

        Assert.All(hits, h => Assert.InRange(h.Strength, 0, 1));
    }

    [Fact]
    public void キックだけならスネアとハイハットは出さない()
    {
        var audio = new float[DrumSynth.SampleRate * 2];
        DrumSynth.Kick(audio, 0.25);
        DrumSynth.Kick(audio, 1.25);
        IReadOnlyList<DrumHit> hits = DrumTranscriber.Transcribe(audio, DrumSynth.SampleRate, CancellationToken.None);
        Assert.Equal([DrumNotes.Kick, DrumNotes.Kick], hits.Select(h => h.Note));
    }

    [Fact]
    public void 小さいもれは音として数えない()
    {
        // 大きいハイハットの後の、とても小さいハイハット（-40dB）は数えない
        var audio = new float[DrumSynth.SampleRate * 2];
        var random = new Random(3);
        DrumSynth.HiHat(audio, 0.25, random, 0.5f);
        DrumSynth.HiHat(audio, 1.25, random, 0.005f);
        IReadOnlyList<DrumHit> hits = DrumTranscriber.Transcribe(audio, DrumSynth.SampleRate, CancellationToken.None);
        DrumHit hit = Assert.Single(hits);
        Assert.Equal(DrumNotes.ClosedHiHat, hit.Note);
    }

    [Fact]
    public void 無音_短すぎる音は何も見つからない()
    {
        Assert.Empty(DrumTranscriber.Transcribe(new float[DrumSynth.SampleRate], DrumSynth.SampleRate, CancellationToken.None));
        Assert.Empty(DrumTranscriber.Transcribe(new float[100], DrumSynth.SampleRate, CancellationToken.None));
    }

    [Fact]
    public void 後ろのフレームの最大()
    {
        Assert.Equal(5f, DrumTranscriber.After([1, 2, 5, 3], 0));
        Assert.Equal(3f, DrumTranscriber.After([1, 2, 5, 3], 3));
    }

    [Fact]
    public void 中止できる()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => DrumTranscriber.Transcribe(new float[DrumSynth.SampleRate], DrumSynth.SampleRate, cancel.Token));
    }
}

public sealed class OnsetDetectorTests
{
    [Fact]
    public void 帯ごとの大きさ_帯の外の音は入らない()
    {
        const int rate = 8000;
        var audio = new float[rate];
        for (int i = 0; i < audio.Length; i++)
        {
            audio[i] = (float)Math.Sin(2 * Math.PI * 1000 * i / rate);
        }

        var detector = new OnsetDetector(rate);
        float[][] energy = detector.BandEnergies(audio, [(900, 1100), (2000, 3000)], CancellationToken.None);
        Assert.Equal((rate - OnsetDetector.FftSize) / OnsetDetector.Hop + 1, energy[0].Length);
        Assert.True(energy[0][5] > 1000 * Math.Max(energy[1][5], 1e-9f));
        Assert.Equal(OnsetDetector.Hop / (double)rate, detector.FrameSeconds, 9);
        Assert.Equal((2 * OnsetDetector.Hop + OnsetDetector.FftSize / 2.0) / rate, detector.FrameToSeconds(2), 9);
    }

    [Fact]
    public void 増え方はデシベルで_小さすぎる音は下限で比べる()
    {
        float[] rise = OnsetDetector.Rise([0, 0, 1000, 1000, 10, 1000]);
        Assert.Equal(0f, rise[0]);
        Assert.Equal(0f, rise[1]);
        Assert.Equal(30f, rise[2], 3); // 下限（最大の 1/1000）から 30dB
        Assert.Equal(0f, rise[3]);
        Assert.Equal(0f, rise[4]); // 減るときは 0
        Assert.Equal(20f, rise[5], 3);
        Assert.Empty(OnsetDetector.Rise([]));
        Assert.All(OnsetDetector.Rise([0, 0]), v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 山を拾う_条件ごと()
    {
        float[] data = new float[40];
        data[5] = 10;   // 拾う
        data[8] = 9;    // 前の山から近すぎる（minGap 8）
        data[20] = 1;   // しきい値未満（0.1 < 0.2）
        data[30] = 8;   // 拾う
        data[31] = 8;   // 同じ値の2つ目は山でない
        var peaks = OnsetDetector.PickPeaks(data, 0.2, 0.05);
        Assert.Equal([5, 30], peaks.Select(p => p.Frame));
        Assert.Equal(1.0, peaks[0].Strength, 6);
        Assert.Equal(0.8, peaks[1].Strength, 6);
    }

    [Fact]
    public void 周りの平均とあまり変わらない山は拾わない()
    {
        // 平らな中の少しだけ高い山
        float[] data = Enumerable.Repeat(1f, 30).ToArray();
        data[15] = 1.02f;
        Assert.Empty(OnsetDetector.PickPeaks(data, 0.2, 0.05));
        Assert.Single(OnsetDetector.PickPeaks(data, 0.2, 0.0));
    }

    [Fact]
    public void 山を拾う_空や0だけなら何もない()
    {
        Assert.Empty(OnsetDetector.PickPeaks([], 0.1, 0));
        Assert.Empty(OnsetDetector.PickPeaks([0, 0, 0], 0.1, 0));
        Assert.Throws<ArgumentNullException>(() => OnsetDetector.PickPeaks(null!, 0.1, 0));
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OnsetDetector(0));
        Assert.Throws<ArgumentNullException>(() => new OnsetDetector(8000).BandEnergies(new float[10], null!, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => OnsetDetector.Rise(null!));
    }
}

public sealed class TempoEstimatorTests
{
    /// <summary>周期 period フレームのとがった並び</summary>
    private static float[] Pulses(int length, double period)
    {
        var data = new float[length];
        for (double t = 0; t < length; t += period)
        {
            data[(int)t] = 1;
        }

        return data;
    }

    [Theory]
    [InlineData(120.0)]
    [InlineData(95.0)]
    [InlineData(150.0)]
    public void 周期からテンポを求める(double tempo)
    {
        const double frame = 256 / 22050.0;
        float[] data = Pulses(3000, 60 / tempo / frame);
        Assert.Equal(tempo, TempoEstimator.Estimate(data, frame), 0);
    }

    [Fact]
    public void 合成した8ビートから120を推定する()
    {
        var (audio, _) = DrumSynth.EightBeat(120, 4);
        var detector = new OnsetDetector(DrumSynth.SampleRate);
        float[] rise = OnsetDetector.Rise(detector.BandEnergies(audio, [(30, 16000)], CancellationToken.None)[0]);
        Assert.Equal(120, TempoEstimator.Estimate(rise, detector.FrameSeconds));
    }

    [Fact]
    public void 短い_平らなときは既定の120()
    {
        const double frame = 256 / 22050.0;
        Assert.Equal(TempoEstimator.DefaultTempo, TempoEstimator.Estimate(new float[10], frame));
        Assert.Equal(TempoEstimator.DefaultTempo, TempoEstimator.Estimate(Enumerable.Repeat(1f, 3000).ToArray(), frame));
    }

    [Fact]
    public void 相関が0以下ばかりなら既定の120()
    {
        // 1 フレーム＝1 秒なら、見るずれは 1 フレームだけ。+1/-1 を繰り返すとそのずれの相関は負
        float[] data = Enumerable.Range(0, 40).Select(i => i % 2 == 0 ? 1f : -1f).ToArray();
        Assert.Equal(TempoEstimator.DefaultTempo, TempoEstimator.Estimate(data, 1.0));
    }

    [Fact]
    public void 範囲の端が最大なら細かく求めない()
    {
        // 1 フレーム＝1 秒、ゆっくり変わる並び → 見るずれは 1 だけ（下限＝上限）→ 60 BPM
        float[] slow = Enumerable.Range(0, 40).Select(i => (float)Math.Sin(i * 0.2)).ToArray();
        Assert.Equal(60, TempoEstimator.Estimate(slow, 1.0));

        // 1.2 秒周期（50 BPM）の波を 0.25 秒ごとに見る → ずれ 1～4 のうち上限の 4（60 BPM）が最大
        float[] wave = Enumerable.Range(0, 80).Select(i => (float)Math.Sin(2 * Math.PI * i * 0.25 / 1.2)).ToArray();
        Assert.Equal(60, TempoEstimator.Estimate(wave, 0.25));
    }

    [Fact]
    public void ならすと端は届く範囲だけで平均する()
    {
        double[] smooth = TempoEstimator.Smooth([9, 0, 0, 0, 0]);
        Assert.Equal(9 * 3 / 6.0, smooth[0], 9);
        Assert.Equal(9 * 2 / 8.0, smooth[1], 9);
        Assert.Equal(9 * 1 / 9.0, smooth[2], 9);
        Assert.Equal(0, smooth[3], 9);
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => TempoEstimator.Estimate(null!, 0.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => TempoEstimator.Estimate([], 0));
    }
}
