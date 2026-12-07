using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Tests.Fakes;

namespace MusicSoftware.Sampler.Tests.Engine;

/// <summary>SampleBuffer（音のデータ）のテスト。</summary>
public class SampleBufferTests
{
    [Theory]
    [InlineData(0, 48000)]
    [InlineData(1, 0)]
    public void 作成_チャンネル数か周波数が0以下なら例外(int channels, int rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SampleBuffer.FromInterleaved(new float[4], channels, rate));
    }

    [Fact]
    public void 作成_モノラルは左右に同じ値()
    {
        SampleBuffer b = SampleBuffer.FromInterleaved(new[] { 0.1f, 0.2f }, 1, 48000);
        Assert.Equal(2, b.FrameCount);
        Assert.Equal(0.2f, b.Get(1, 0));
        Assert.Equal(0.2f, b.Get(1, 1));
        Assert.False(b.IsTruncated);
    }

    [Fact]
    public void 作成_ステレオはそのまま_3チャンネル以上は最初の2つ()
    {
        SampleBuffer stereo = SampleBuffer.FromInterleaved(new[] { 0.1f, 0.2f }, 2, 48000);
        Assert.Equal(0.1f, stereo.Get(0, 0));
        Assert.Equal(0.2f, stereo.Get(0, 1));

        SampleBuffer three = SampleBuffer.FromInterleaved(new[] { 0.1f, 0.2f, 0.9f }, 3, 48000);
        Assert.Equal(1, three.FrameCount);
        Assert.Equal(0.2f, three.Get(0, 1));
    }

    [Fact]
    public void 作成_周波数が違えば線形補間で48kHzにする()
    {
        // 24kHz の 0,1 → 48kHz の 0, 0.5, 1, 1（最後は端を超えないように同じ値）
        SampleBuffer b = SampleBuffer.FromInterleaved(new[] { 0f, 1f }, 1, 24000);
        Assert.Equal(4, b.FrameCount);
        Assert.Equal(0.5f, b.Get(1, 0), 3);
        Assert.Equal(1f, b.Get(3, 0), 3);
    }

    [Fact]
    public void 作成_上限を超えたら切る_同じ周波数()
    {
        var data = new float[SampleBuffer.MaxFrames + 10];
        SampleBuffer b = SampleBuffer.FromInterleaved(data, 1, 48000);
        Assert.Equal(SampleBuffer.MaxFrames, b.FrameCount);
        Assert.True(b.IsTruncated);
        Assert.Equal(TimeSpan.FromSeconds(SampleBuffer.MaxSeconds), b.Duration);
    }

    [Fact]
    public void 作成_上限を超えたら切る_変換あり()
    {
        var data = new float[24000 * (SampleBuffer.MaxSeconds + 1)];
        SampleBuffer b = SampleBuffer.FromInterleaved(data, 1, 24000);
        Assert.Equal(SampleBuffer.MaxFrames, b.FrameCount);
        Assert.True(b.IsTruncated);
    }

    [Fact]
    public void 無音_負の長さは0_範囲外の値は0()
    {
        Assert.Equal(0, SampleBuffer.Silence(-5).FrameCount);
        SampleBuffer b = SampleBuffer.Silence(3);
        Assert.Equal(3, b.FrameCount);
        Assert.Equal(6, b.AsSpan().Length);
        Assert.Equal(0f, b.Get(-1, 0));
        Assert.Equal(0f, b.Get(3, 0));
    }

    [Fact]
    public void 波形_区間数が0以下か音が空なら空()
    {
        Assert.Empty(TestSamples.Constant(10, 0.5f).BuildPeaks(0));
        Assert.Empty(SampleBuffer.Silence(0).BuildPeaks(10));
    }

    [Fact]
    public void 波形_区間ごとの最大振幅_1を超えたら1()
    {
        SampleBuffer b = SampleBuffer.FromInterleaved(new[] { 0.1f, -0.5f, 2f, 0.2f }, 1, 48000);
        float[] peaks = b.BuildPeaks(2);
        Assert.Equal(new[] { 0.5f, 1f }, peaks);
    }

    [Fact]
    public void 波形_区間数がフレーム数より多くても作れる()
    {
        SampleBuffer b = TestSamples.Constant(2, 0.3f);
        float[] peaks = b.BuildPeaks(5);
        Assert.Equal(5, peaks.Length);
        Assert.All(peaks, p => Assert.Equal(0.3f, p, 3));
    }
}
