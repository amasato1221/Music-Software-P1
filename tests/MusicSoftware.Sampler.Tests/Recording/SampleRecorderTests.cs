using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Recording;

namespace MusicSoftware.Sampler.Tests.Recording;

/// <summary>SampleRecorder（録音をためる）のテスト。</summary>
public class SampleRecorderTests
{
    [Fact]
    public void 録音中でなければためない()
    {
        var rec = new SampleRecorder();
        Assert.False(rec.Append(new float[10]));
        Assert.False(rec.IsRecording);
        Assert.Null(rec.Stop());
    }

    [Fact]
    public void ためて音にする_長さが分かる()
    {
        var rec = new SampleRecorder();
        rec.Start(2, 48000);
        Assert.True(rec.IsRecording);
        Assert.False(rec.Append(new float[9600]));
        Assert.Equal(TimeSpan.FromSeconds(0.1), rec.Elapsed);
        SampleBuffer buffer = rec.Stop()!;
        Assert.Equal(4800, buffer.FrameCount);
        Assert.False(rec.IsRecording);
        Assert.Equal(TimeSpan.Zero, rec.Elapsed);
    }

    [Fact]
    public void チャンネル数と周波数は1以上にする_1フレーム未満なら音にならない()
    {
        var rec = new SampleRecorder();
        rec.Start(0, 0);
        rec.Append(Array.Empty<float>());
        Assert.Null(rec.Stop());

        rec.Start(2, 48000);
        rec.Append(new float[1]);
        Assert.Null(rec.Stop());
    }

    [Fact]
    public void 上限に達したら一度だけ知らせて以後はためない()
    {
        var rec = new SampleRecorder();
        rec.Start(1, 1000);
        Assert.False(rec.Append(new float[SampleBuffer.MaxSeconds * 1000 - 10]));
        Assert.True(rec.Append(new float[100]));
        Assert.True(rec.IsFull);
        Assert.False(rec.Append(new float[100]));
        Assert.Equal(TimeSpan.FromSeconds(SampleBuffer.MaxSeconds), rec.Elapsed);

        // 次の録音では元に戻る
        rec.Start(1, 1000);
        Assert.False(rec.IsFull);
    }
}
