using MusicSoftware.Audio.Analysis;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.Timing;

namespace MusicSoftware.AudioEdit.Tests.Timing;

/// <summary>TimeMap（位置の対応）と WsolaStretcher（伸び縮み）のテスト。</summary>
public sealed class StretchTests
{
    private const int Rate = AudioClip.SampleRate;

    [Fact]
    public void 対応点の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new TimeMap(null!));
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (0.0, 0.0) }));
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (1.0, 0.0), (2.0, 2.0) }));
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (0.0, 1.0), (2.0, 2.0) }));
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (0.0, 0.0), (0.0, 2.0) }));
        Assert.Throws<ArgumentException>(() => new TimeMap(new[] { (0.0, 0.0), (2.0, 0.0) }));
    }

    [Fact]
    public void 折れ線で対応し_範囲外は端の割合で延ばす()
    {
        var map = new TimeMap(new[] { (0.0, 0.0), (100.0, 200.0), (300.0, 300.0) });
        Assert.Equal(3, map.Count);
        Assert.Equal(300, map.SourceLength);
        Assert.Equal(300, map.TargetLength);
        Assert.False(map.IsIdentity);
        Assert.Equal(100, map.ToTarget(50));
        Assert.Equal(200, map.ToTarget(100)); // ちょうど点の上
        Assert.Equal(250, map.ToTarget(200));
        Assert.Equal(-20, map.ToTarget(-10));
        Assert.Equal(350, map.ToTarget(400));
        Assert.Equal(50, map.ToSource(100));
        Assert.Equal(200, map.ToSource(250));
        Assert.Equal(-5, map.ToSource(-10));
    }

    [Fact]
    public void 何もしない対応()
    {
        TimeMap map = TimeMap.Identity(1000);
        Assert.True(map.IsIdentity);
        Assert.Equal(1000, map.TargetLength);
        Assert.Equal(1, TimeMap.Identity(0).TargetLength);
        AudioClip clip = TestClips.Constant(1000, 0.5f);
        Assert.Same(clip, WsolaStretcher.Render(clip, map));
        Assert.Throws<ArgumentNullException>(() => WsolaStretcher.Render(null!, map));
        Assert.Throws<ArgumentNullException>(() => WsolaStretcher.Render(clip, null!));
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(0.5)]
    [InlineData(1.25)]
    public void 伸び縮みしても音の高さは変わらない(double ratio)
    {
        AudioClip clip = TestSignals.ToClip(TestSignals.Sine(440, 2));
        var map = new TimeMap(new[] { (0.0, 0.0), ((double)clip.FrameCount, clip.FrameCount * ratio) });
        AudioClip result = WsolaStretcher.Render(clip, map);
        Assert.Equal((int)Math.Round(clip.FrameCount * ratio), result.FrameCount);

        // 真ん中の 0.5 秒の 0 をまたぐ回数 ≒ 440 × 0.5
        float[] left = TestSignals.Left(result);
        int mid = left.Length / 2;
        int crossings = TestSignals.ZeroCrossings(left, mid - Rate / 4, mid + Rate / 4);
        Assert.InRange(crossings, 215, 225);

        // 音量もほぼ保たれる（大きく欠けたり重なったりしない）
        double rms = Math.Sqrt(left.Skip(mid - Rate / 4).Take(Rate / 2).Average(v => v * v));
        Assert.InRange(rms, 0.3, 0.42);
    }

    [Fact]
    public void 伸び縮みしない所は元の音そのまま()
    {
        // 前半は等倍、後半だけ伸ばす：前半（重なりの手前まで）は元と同じ値
        AudioClip clip = TestSignals.ToClip(TestSignals.Clicks(1, new[] { 0.1, 0.6 }));
        var map = new TimeMap(new[] { (0.0, 0.0), (24000.0, 24000.0), (48000.0, 60000.0) });
        AudioClip result = WsolaStretcher.Render(clip, map);
        for (int i = 0; i < 23000; i += 7)
        {
            Assert.Equal(clip.Get(i, 0), result.Get(i, 0), 4);
        }
    }

    [Fact]
    public void 打音を動かすと動かした先で鳴る()
    {
        AudioClip clip = TestSignals.ToClip(TestSignals.Clicks(2, new[] { 0.5, 1.0, 1.5 }));

        // 1.0 秒の打音を 1.08 秒へ
        var map = new TimeMap(new[] { (0.0, 0.0), (0.5 * Rate, 0.5 * Rate), (1.0 * Rate, 1.08 * Rate), (1.5 * Rate, 1.5 * Rate), (2.0 * Rate, 2.0 * Rate) });
        AudioClip result = WsolaStretcher.Render(clip, map);
        IReadOnlyList<int> onsets = OnsetEnvelope.Compute(result.ToMono(), Rate).PickOnsets(0.5);
        Assert.Equal(3, onsets.Count);
        Assert.InRange(onsets[1] / (double)Rate, 1.065, 1.095);
        Assert.InRange(onsets[0] / (double)Rate, 0.485, 0.515);
        Assert.InRange(onsets[2] / (double)Rate, 1.485, 1.515);
    }

    [Fact]
    public void 中止できる()
    {
        AudioClip clip = TestClips.Constant(48000, 0.5f);
        var map = new TimeMap(new[] { (0.0, 0.0), (48000.0, 96000.0) });
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => WsolaStretcher.Render(clip, map, cts.Token));
    }
}
