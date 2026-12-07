using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Tests.Fakes;

namespace MusicSoftware.Sampler.Tests.Engine;

/// <summary>SamplerVoice（1つの発音）のテスト。</summary>
public class SamplerVoiceTests
{
    private static PadSound Sound(SampleBuffer buffer, SampleRegion? region = null, double attack = 0, double release = 0, bool gate = false, float volume = 1f) =>
        new(buffer, region ?? SampleRegion.Full, 60, volume, gate, attack, release);

    private static float[] Left(SamplerVoice voice, int frames, double bend = 0)
    {
        var buffer = new float[frames * 2];
        voice.Render(buffer, bend);
        return Enumerable.Range(0, frames).Select(i => buffer[i * 2]).ToArray();
    }

    [Fact]
    public void 元の高さで最後まで鳴らして終わる()
    {
        var voice = new SamplerVoice(Sound(TestSamples.Ramp(4, 0.1f)), 60, 0, 1f, 0);
        float[] left = Left(voice, 6);
        Assert.Equal(new[] { 0f, 0.1f, 0.2f, 0.3f, 0f, 0f }, left.Select(v => (float)Math.Round(v, 4)));
        Assert.True(voice.IsFinished);
    }

    [Fact]
    public void 音量と強さをかける()
    {
        var voice = new SamplerVoice(Sound(TestSamples.Constant(4, 1f), volume: 0.5f), 60, 0, 0.5f, 0);
        Assert.Equal(0.25f, Left(voice, 1)[0], 4);
    }

    [Fact]
    public void 一オクターブ上は2倍の速さで読む_ピッチベンドも足す()
    {
        var up = new SamplerVoice(Sound(TestSamples.Ramp(10, 0.1f)), 72, 12, 1f, 0);
        Assert.Equal(0.2f, Left(up, 2)[1], 4);

        var bend = new SamplerVoice(Sound(TestSamples.Ramp(10, 0.1f)), 60, 0, 1f, 0);
        Assert.Equal(0.2f, Left(bend, 2, bend: 12)[1], 4);
    }

    [Fact]
    public void 半分の速さなら間を補間する()
    {
        var down = new SamplerVoice(Sound(TestSamples.Ramp(10, 0.1f)), 48, -12, 1f, 0);
        Assert.Equal(0.05f, Left(down, 2)[1], 4);
    }

    [Fact]
    public void ループは範囲の中をくり返す()
    {
        // 10 フレームの 0.2～0.6 → フレーム 2～5 をくり返す
        var region = new SampleRegion(0, 1, 0.2, 0.6, true);
        var voice = new SamplerVoice(Sound(TestSamples.Ramp(10, 1f), region), 60, 0, 1f, 0);
        float[] left = Left(voice, 9);
        Assert.Equal(new[] { 0f, 1f, 2f, 3f, 4f, 5f, 2f, 3f, 4f }, left);
        Assert.False(voice.IsFinished);
        Assert.True(voice.StopsOnRelease);
    }

    [Fact]
    public void ループの幅が1フレーム未満ならループしない()
    {
        // 10 フレームの 0.5～0.501 はどちらもフレーム 5 になる
        var region = new SampleRegion(0, 1, 0.5, 0.501, true);
        var voice = new SamplerVoice(Sound(TestSamples.Ramp(10, 1f), region), 60, 0, 1f, 0);
        Left(voice, 12);
        Assert.True(voice.IsFinished);
    }

    [Fact]
    public void 開始と終了の範囲だけ鳴らす()
    {
        var region = new SampleRegion(0.5, 0.7, 0, 1, false);
        var voice = new SamplerVoice(Sound(TestSamples.Ramp(10, 1f), region), 60, 0, 1f, 0);
        Assert.Equal(new[] { 5f, 6f, 0f }, Left(voice, 3));
    }

    [Fact]
    public void 立ち上がりがあれば0から上がる()
    {
        // 1ms = 48 フレームで 1 に達する
        var voice = new SamplerVoice(Sound(TestSamples.Constant(100, 1f), attack: 1), 60, 0, 1f, 0);
        float[] left = Left(voice, 60);
        Assert.Equal(0f, left[0]);
        Assert.True(left[24] > 0.4f && left[24] < 0.6f);
        Assert.Equal(1f, left[59], 4);
    }

    [Fact]
    public void 余韻0なら1フレームで止まる()
    {
        var voice = new SamplerVoice(Sound(TestSamples.Constant(100, 1f), gate: true), 60, 0, 1f, 0);
        voice.Release(quick: false);
        Assert.True(voice.IsReleasing);
        Left(voice, 2);
        Assert.True(voice.IsFinished);
    }

    [Fact]
    public void 余韻中に速い停止が来たら速い方を使う_遅い停止は無視する()
    {
        var voice = new SamplerVoice(Sound(TestSamples.Constant(48000, 1f), release: 1000), 60, 0, 1f, 0);
        voice.Release(quick: false);
        voice.Release(quick: true);
        voice.Release(quick: false);

        // 速い停止（5ms = 240 フレーム）で止まる
        Left(voice, 300);
        Assert.True(voice.IsFinished);
    }

    [Fact]
    public void 長さ0の音は最初から終わっている()
    {
        var voice = new SamplerVoice(Sound(SampleBuffer.Silence(0)), 60, 0, 1f, 7);
        Assert.True(voice.IsFinished);
        Assert.Equal(7, voice.Age);
        Assert.Equal(60, voice.Note);
        Assert.False(voice.StopsOnRelease);
    }
}
