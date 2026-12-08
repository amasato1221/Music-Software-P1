using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Tests.Fakes;

namespace MusicSoftware.AudioEdit.Tests.Audio;

/// <summary>ClipPlayer（試聴用の再生器）のテスト。</summary>
public sealed class ClipPlayerTests
{
    [Fact]
    public void 最初は鳴らさず無音で埋める()
    {
        var player = new ClipPlayer();
        var buffer = new float[8];
        Array.Fill(buffer, 9f);
        Assert.Equal(8, player.Read(buffer));
        Assert.All(buffer, v => Assert.Equal(0f, v));
        Assert.False(player.IsPlaying);
        Assert.Null(player.Clip);
        Assert.Equal(0, player.PositionFrame);
        Assert.Equal(48000, player.WaveFormat.SampleRate);
        Assert.Equal(2, player.WaveFormat.Channels);
    }

    [Fact]
    public void 指定位置から鳴らし_最後まで鳴ると止まり残りは無音()
    {
        var player = new ClipPlayer();
        AudioClip clip = TestClips.Ramp(4, 1f);
        player.Play(clip, 1);
        Assert.True(player.IsPlaying);
        Assert.Same(clip, player.Clip);

        var buffer = new float[10];
        player.Read(buffer);
        Assert.Equal(new[] { 1f, 1f, 2f, 2f, 3f, 3f, 0f, 0f, 0f, 0f }, buffer);
        Assert.False(player.IsPlaying);
        Assert.Equal(4, player.PositionFrame);
    }

    [Fact]
    public void 途中まで読むと位置が進み_止めると無音()
    {
        var player = new ClipPlayer();
        player.Play(TestClips.Constant(100, 0.5f), 0);
        var buffer = new float[5]; // 奇数は偶数に切り下げて読む
        player.Read(buffer);
        Assert.Equal(new[] { 0.5f, 0.5f, 0.5f, 0.5f, 0f }, buffer);
        Assert.Equal(2, player.PositionFrame);
        Assert.True(player.IsPlaying);

        player.Stop();
        player.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(0f, v));
        Assert.Equal(2, player.PositionFrame);
    }

    [Fact]
    public void 位置は範囲に収め_末尾からは鳴らさない()
    {
        var player = new ClipPlayer();
        AudioClip clip = TestClips.Constant(10, 0.5f);
        player.Play(clip, -3);
        Assert.Equal(0, player.PositionFrame);
        player.Play(clip, 99);
        Assert.Equal(10, player.PositionFrame);
        Assert.False(player.IsPlaying);
        Assert.Throws<ArgumentNullException>(() => player.Play(null!, 0));
    }
}
