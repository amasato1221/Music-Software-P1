using MusicSoftware.Audio.Analysis;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.Timing;

namespace MusicSoftware.AudioEdit.Tests.Timing;

/// <summary>OnsetEnvelope（打点検出）と TempoDetector（テンポ検出）のテスト。</summary>
public sealed class DetectionTests
{
    private const int Rate = AudioClip.SampleRate;

    [Fact]
    public void 打点の頭を10ms程度のずれで見つける()
    {
        double[] times = { 0.5, 1.1, 1.45, 2.3, 3.0 };
        OnsetEnvelope env = OnsetEnvelope.Compute(TestSignals.Clicks(4, times), Rate);
        IReadOnlyList<int> onsets = env.PickOnsets(0.5);
        Assert.Equal(times.Length, onsets.Count);
        for (int i = 0; i < times.Length; i++)
        {
            Assert.InRange(onsets[i] / (double)Rate - times[i], -0.015, 0.015);
        }

        Assert.Equal(Rate, env.SampleRate);
        Assert.Equal(512.0 / Rate, env.SecondsPerValue, 9);
    }

    [Fact]
    public void 感度が高いほど小さな打点も拾う_範囲外は収める()
    {
        // 大きい打点の間に小さい打点（1/20 の大きさ）
        float[] loud = TestSignals.Clicks(3, new[] { 0.5, 1.5, 2.5 });
        float[] soft = TestSignals.Clicks(3, new[] { 1.0, 2.0 }, seed: 2);
        for (int i = 0; i < loud.Length; i++)
        {
            loud[i] += soft[i] * 0.05f;
        }

        OnsetEnvelope env = OnsetEnvelope.Compute(loud, Rate);
        int low = env.PickOnsets(-1).Count;
        int high = env.PickOnsets(2).Count;
        Assert.Equal(3, low);
        Assert.Equal(5, high);
        Assert.Equal(low, env.PickOnsets(0).Count);
        Assert.Equal(high, env.PickOnsets(1).Count);
    }

    [Fact]
    public void 最小の間隔より近い打点は1つにする()
    {
        OnsetEnvelope env = OnsetEnvelope.Compute(TestSignals.Clicks(2, new[] { 0.5, 0.57, 1.2 }), Rate);
        Assert.Equal(3, env.PickOnsets(0.5).Count);
        Assert.Equal(2, env.PickOnsets(0.5, minIntervalSeconds: 0.1).Count);
    }

    [Fact]
    public void 無音や短すぎる音は打点なし_引数の確認()
    {
        Assert.Empty(OnsetEnvelope.Compute(new float[100], Rate).Values);
        Assert.Empty(OnsetEnvelope.Compute(new float[100], Rate).PickOnsets(0.5));
        Assert.Empty(OnsetEnvelope.Compute(new float[Rate], Rate).PickOnsets(0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => OnsetEnvelope.Compute(new float[10], 0));
    }

    [Fact]
    public void 同じ値が並ぶ山は最初の所を打点にする_周りより十分大きくなければ選ばない()
    {
        // 平らな所（先頭も同じ値が並ぶ山だが、周りの平均の 1.1 倍に届かない）と、なだらかな山 4.2
        var values = new float[40];
        Array.Fill(values, 4f);
        values[10] = 50;
        values[11] = 50;
        values[30] = 4.2f;
        OnsetEnvelope env = OnsetEnvelope.FromValues(values, Rate);
        IReadOnlyList<int> onsets = env.PickOnsets(1, minIntervalSeconds: 0);
        Assert.Equal(new[] { 10 * OnsetEnvelope.HopSize }, onsets);
    }

    [Theory]
    [InlineData(100, 0.3)]
    [InlineData(128, 0.1)]
    [InlineData(90, 0.5)]
    [InlineData(160, 0.2)]
    public void 一定のテンポの音のテンポと最初の拍を出す(double bpm, double first)
    {
        OnsetEnvelope env = OnsetEnvelope.Compute(TestSignals.Clicks(20, TestSignals.Beats(bpm, first, 20)), Rate);
        TempoEstimate tempo = TempoDetector.Detect(env);
        Assert.InRange(tempo.Bpm, bpm - 1, bpm + 1);
        Assert.InRange(tempo.FirstBeatSeconds, first - 0.03, first + 0.03);
        Assert.InRange(tempo.Confidence, 0.05, 1);
    }

    [Fact]
    public void 短すぎる_無音ならテンポ120で確からしさ0()
    {
        Assert.Equal(new TempoEstimate(120, 0, 0), TempoDetector.Detect(OnsetEnvelope.Compute(new float[Rate], Rate)));
        Assert.Equal(new TempoEstimate(120, 0, 0), TempoDetector.Detect(OnsetEnvelope.Compute(new float[Rate * 5], Rate)));
        Assert.Throws<ArgumentNullException>(() => TempoDetector.Detect(null!));
    }

    [Fact]
    public void 探す範囲より速い周期でも範囲内のテンポを返す()
    {
        // 一番速いテンポ（200 BPM）より細かい周期の値：相関は下限のずらし幅で一番大きく、そこは山にならない（細かくしない）
        var values = new float[1000];
        for (int i = 0; i < values.Length; i += 3)
        {
            values[i] = 1;
        }

        TempoEstimate tempo = TempoDetector.Detect(OnsetEnvelope.FromValues(values, Rate));
        Assert.InRange(tempo.Bpm, 55, 210);
        Assert.InRange(tempo.FirstBeatSeconds, 0, 60 / tempo.Bpm);
    }

    [Fact]
    public void 周期を細かくする_山なら半端な値_山でなければそのまま()
    {
        // 周期 10 の値：ずらし幅 10 は相関の山、15 は谷
        var x = new double[200];
        for (int i = 0; i < x.Length; i += 10)
        {
            x[i] = 1;
        }

        Assert.InRange(TempoDetector.RefinePeriod(x, 10), 9.5, 10.5);
        Assert.Equal(15, TempoDetector.RefinePeriod(x, 15));
    }

    [Fact]
    public void 拍の当てはめ_拍が1つ_大きく外れたら使わない_前にはみ出したら1拍足す()
    {
        // 拍が1つしか見つからない
        var single = new float[400];
        single[0] = 1;
        Assert.Equal((0.0, 100.0), TempoDetector.FitBeats(single, 0, 100));

        // 見つかった拍が 0 と 115（周期 100 より 15% 長い）→ 使わない
        var drift = new float[400];
        drift[0] = 1;
        drift[115] = 1;
        Assert.Equal((0.0, 100.0), TempoDetector.FitBeats(drift, 0, 100));

        // 拍が 0, 98, 200 → 当てはめた周期 100、最初の拍 -0.67 → 1拍足して 99.33
        var shifted = new float[400];
        shifted[0] = 1;
        shifted[98] = 1;
        shifted[200] = 1;
        (double phase, double period) = TempoDetector.FitBeats(shifted, 0, 100);
        Assert.Equal(100, period, 6);
        Assert.Equal(100 - 2.0 / 3, phase, 6);

        (double p2, double r2) = TempoDetector.FitBeats(new float[] { 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0 }, 3, 10);
        Assert.Equal(3, p2, 6);
        Assert.Equal(10, r2, 6);
    }
}
