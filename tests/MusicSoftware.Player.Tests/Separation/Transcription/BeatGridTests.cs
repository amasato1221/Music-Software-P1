using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

/// <summary>テンポの細かい値と拍の頭の位置、拍への置き方・強弱・音量（1.6 で追加）。</summary>
public sealed class BeatGridTests
{
    /// <summary>指定のテンポ・最初の拍の位置で、拍ごとに立ち上がる並び</summary>
    private static float[] Pulses(double tempo, double firstBeat, double seconds, double frameSeconds)
    {
        var data = new float[(int)(seconds / frameSeconds)];
        for (double t = firstBeat; t < seconds; t += 60 / tempo)
        {
            int i = (int)Math.Round(t / frameSeconds);
            if (i < data.Length)
            {
                data[i] = 1;
            }
        }

        return data;
    }

    [Theory]
    [InlineData(119.6, 0.137)]
    [InlineData(96.33, 0.42)]
    [InlineData(140.0, 0.0)]
    public void 細かいテンポと最初の拍の位置を求める(double tempo, double firstBeat)
    {
        const double frame = 256.0 / 22050;
        float[] data = Pulses(tempo, firstBeat, 180, frame);
        double rough = TempoEstimator.Estimate(data, frame);
        BeatGrid grid = BeatGridEstimator.Fit(data, frame, 0, rough);
        Assert.Equal(tempo, grid.Tempo, 0.05);
        Assert.Equal(firstBeat, grid.FirstBeatSeconds, 0.012);

        // 3 分の曲の最後の拍のずれが、整数に丸めたときより小さい
        int beats = (int)((180 - firstBeat) * tempo / 60);
        double Drift(double t) => Math.Abs(beats * 60 / t - beats * 60 / tempo);
        Assert.True(Drift(grid.Tempo) <= Drift(Math.Round(tempo)) + 1e-9);
    }

    [Fact]
    public void フレーム0の位置を足し_1拍で折り返す()
    {
        const double frame = 0.01;
        float[] data = Pulses(120, 0.3, 30, frame);
        BeatGrid grid = BeatGridEstimator.Fit(data, frame, 0.25, 120);
        Assert.Equal(120, grid.Tempo, 0.05);
        Assert.Equal(0.05, grid.FirstBeatSeconds, 0.012); // 0.3 + 0.25 = 0.55 秒 → 1 拍 0.5 秒で折り返して 0.05 秒
    }

    [Fact]
    public void 立ち上がりがなければ_おおよそのテンポと0秒()
    {
        Assert.Equal(new BeatGrid(119.57, 0), BeatGridEstimator.Fit(new float[500], 0.01, 0, 119.5678));
        Assert.Equal(new BeatGrid(120, 0), BeatGridEstimator.Fit([], 0.01, 0, 120));
    }

    [Fact]
    public void 中止できる_引数の確認()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => BeatGridEstimator.Fit(Pulses(120, 0, 10, 0.01), 0.01, 0, 120, cancel.Token));
        Assert.Throws<ArgumentNullException>(() => BeatGridEstimator.Fit(null!, 0.01, 0, 120));
        Assert.Throws<ArgumentOutOfRangeException>(() => BeatGridEstimator.Fit([], 0, 0, 120));
        Assert.Throws<ArgumentOutOfRangeException>(() => BeatGridEstimator.Fit([], 0.01, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => BeatGrid.LeadInBeats(0, 0));
    }

    [Fact]
    public void くしの強さ_端は最後の値_歯が1本もなければ0()
    {
        double[] data = [1, 0, 3];
        Assert.Equal((1 + 3) / 2.0, BeatGridEstimator.CombScore(data, 0, 2));   // 0 と 2
        Assert.Equal(0.5, BeatGridEstimator.CombScore(data, 0.5, 10));          // 0.5（1 と 0 の間）
        Assert.Equal(3, BeatGridEstimator.CombScore([3], 0, 1));                // 最後の要素（次がない）
        Assert.Equal(0, BeatGridEstimator.CombScore(data, 5, 1));               // 歯が届かない
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(0.25, 0.25)]
    [InlineData(1.75, 0.75)]
    [InlineData(-0.25, 0.75)]
    [InlineData(-1e-20, 0.0)] // 浮動小数点で 1 になってしまう場合は 0
    public void 折り返し(double value, double expected)
    {
        Assert.Equal(expected, BeatGridEstimator.Wrap(value), 12);
    }

    [Theory]
    [InlineData(120, 0.0, 0.0)]     // 拍の頭が 0 秒 → 足さない
    [InlineData(120, 0.005, 0.0)]   // 0.01 拍（0.02 拍より近い）→ 足さない
    [InlineData(120, 0.125, 0.75)]  // 0.25 拍 → 0.75 拍足すと拍の頭が 1 拍目
    [InlineData(120, 0.625, 0.75)]  // 1 拍以上でも折り返す
    public void 曲の頭の前に足す拍数(double tempo, double firstBeat, double expected)
    {
        Assert.Equal(expected, BeatGrid.LeadInBeats(tempo, firstBeat), 9);
    }

    [Fact]
    public void 足す拍数をつけて拍に置く()
    {
        // 0.125 秒（120 BPM で 0.25 拍）＋ 0.75 拍 → 1 拍目
        Assert.Equal((1.0, 0.5), BeatPlacement.Place(0.125, 0.375, 120, 0.25, 0.75));
        Assert.Equal((1.0, 0.5), BeatPlacement.Place(0.125, 0.375, 120, 0, 0.75));
        Assert.Equal((0.25, 0.5), BeatPlacement.Place(0.125, 0.375, 120, 0));    // 足さない（既定）
    }

    [Theory]
    [InlineData(0.5, 1.0, 0.625)]  // 半分 → 0.25 + 0.75 × 0.5
    [InlineData(1.0, 1.0, 1.0)]    // いちばん大きい音
    [InlineData(2.0, 1.0, 1.0)]    // 上限
    [InlineData(0.0, 1.0, 0.25)]   // 下限
    [InlineData(0.3, 0.0, 1.0)]    // 基準が 0 以下なら 1
    public void パートの中の強弱(double amplitude, double loudest, double expected)
    {
        Assert.Equal(expected, BeatPlacement.RelativeStrength(amplitude, loudest), 9);
    }

    [Fact]
    public void 実効値()
    {
        Assert.Equal(0, TrackLevels.Rms([]));
        Assert.Equal(0.5, TrackLevels.Rms([0.5f, -0.5f, 0.5f, -0.5f]), 6);
    }

    [Fact]
    public void 音量はいちばん大きいパートを基準にした比_下限と対象外()
    {
        // 判定: 対象か（真・偽）× 音があるか（真・偽）
        IReadOnlyList<double?> volumes = TrackLevels.Volumes([0.2, 0.1, 0.001, 0.2], [true, true, true, false]);
        Assert.Equal([0.8, 0.4, 0.08, null], volumes);
        Assert.Equal([null, null], TrackLevels.Volumes([0, 0], [true, false]));
        Assert.Empty(TrackLevels.Volumes([], []));
        Assert.Throws<ArgumentException>(() => TrackLevels.Volumes([1], []));
        Assert.Throws<ArgumentNullException>(() => TrackLevels.Volumes(null!, []));
        Assert.Throws<ArgumentNullException>(() => TrackLevels.Volumes([], null!));
    }
}
