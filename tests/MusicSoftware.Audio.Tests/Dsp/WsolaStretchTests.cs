using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Tests.Dsp;

/// <summary>
/// 共用に移した TimeMap（位置の対応）と WsolaStretch（高さを変えない伸び縮み）のテスト（Issue #166）。
/// オーディオ編集のタイミング補正とシーケンサーの音声クリップのテンポ合わせが同じ部品を使う。
/// </summary>
public sealed class WsolaStretchTests
{
    private const int Rate = 48000;

    /// <summary>左右同じ正弦波（ステレオの左右交互）</summary>
    private static float[] Sine(double hz, double seconds)
    {
        int frames = (int)(Rate * seconds);
        var data = new float[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            float v = (float)(0.5 * Math.Sin(2 * Math.PI * hz * f / Rate));
            data[f * 2] = v;
            data[(f * 2) + 1] = v;
        }

        return data;
    }

    private static int ZeroCrossings(float[] stereo, int fromFrame, int toFrame)
    {
        int count = 0;
        for (int f = fromFrame + 1; f < toFrame; f++)
        {
            if ((stereo[(f - 1) * 2] < 0) != (stereo[f * 2] < 0))
            {
                count++;
            }
        }

        return count;
    }

    [Fact]
    public void U_WS_01_対応点の確認_引数の誤りはすべて例外()
    {
        Assert.Throws<ArgumentNullException>(() => new TimeMap(null!));
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (0.0, 0.0) }));

        // 最初の点：元の位置だけ 0 でない／編集後の位置だけ 0 でない（条件網羅）
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (1.0, 0.0), (2.0, 2.0) }));
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (0.0, 1.0), (2.0, 2.0) }));

        // 増えていない：元の位置だけ／編集後の位置だけ（条件網羅）
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (0.0, 0.0), (0.0, 2.0) }));
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (0.0, 0.0), (2.0, 0.0) }));
    }

    [Fact]
    public void U_WS_02_折れ線で対応し_点の上と範囲外も計算できる()
    {
        var map = new TimeMap(new[] { (0.0, 0.0), (100.0, 200.0), (300.0, 300.0) });
        Assert.Equal(3, map.Count);
        Assert.Equal(300, map.SourceLength);
        Assert.Equal(300, map.TargetLength);
        Assert.False(map.IsIdentity);
        Assert.Equal(100, map.ToTarget(50));
        Assert.Equal(200, map.ToTarget(100));
        Assert.Equal(-20, map.ToTarget(-10));
        Assert.Equal(350, map.ToTarget(400));
        Assert.Equal(50, map.ToSource(100));
        Assert.Equal(-5, map.ToSource(-10));
    }

    [Fact]
    public void U_WS_03_何もしない対応_長さ0は1にする()
    {
        TimeMap map = TimeMap.Identity(1000);
        Assert.True(map.IsIdentity);
        Assert.Equal(1000, map.TargetLength);
        Assert.Equal(1, TimeMap.Identity(0).TargetLength);
        Assert.True(TimeMap.Identity(0).IsIdentity);
    }

    [Fact]
    public void U_WS_04_何もしない対応なら元の音そのまま()
    {
        float[] sine = Sine(440, 0.5);
        float[] result = WsolaStretch.Render(sine, TimeMap.Identity(sine.Length / 2));
        Assert.Equal(sine.Length, result.Length);
        for (int i = 0; i < result.Length; i += 11)
        {
            Assert.Equal(sine[i], result[i], 4);
        }
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(0.5)]
    [InlineData(1.25)]
    public void U_WS_05_伸び縮みしても音の高さは変わらない(double ratio)
    {
        float[] sine = Sine(440, 2);
        int frames = sine.Length / 2;
        var map = new TimeMap(new[] { (0.0, 0.0), ((double)frames, frames * ratio) });
        float[] result = WsolaStretch.Render(sine, map);
        Assert.Equal((int)Math.Round(frames * ratio) * 2, result.Length);
        // 真ん中の 0.5 秒で 0 をまたぐ回数 ≒ 440 × 2 × 0.5（上り・下りとも数える）
        int mid = result.Length / 4;
        Assert.InRange(ZeroCrossings(result, mid - (Rate / 4), mid + (Rate / 4)), 430, 450);
    }

    [Fact]
    public void U_WS_06_対応がnullなら例外_中止できる()
    {
        float[] sine = Sine(440, 1);
        Assert.Throws<ArgumentNullException>(() => WsolaStretch.Render(sine, null!));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var map = new TimeMap(new[] { (0.0, 0.0), (48000.0, 96000.0) });
        Assert.Throws<OperationCanceledException>(() => WsolaStretch.Render(sine, map, cts.Token));
    }

    [Fact]
    public void U_WS_07_元の音より長い対応でも_ない所は無音で埋める()
    {
        // 元の長さ 1000 フレームの音に 4000 フレーム分の対応（範囲外の読み出しは 0）
        float[] sine = Sine(440, 1000.0 / Rate);
        var map = new TimeMap(new[] { (0.0, 0.0), (4000.0, 8000.0) });
        float[] result = WsolaStretch.Render(sine, map);
        Assert.Equal(16000, result.Length);
        Assert.Equal(0f, result[^1]);
        Assert.Equal(0f, result[^2]);
    }
}
