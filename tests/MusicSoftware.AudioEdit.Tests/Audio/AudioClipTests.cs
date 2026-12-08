using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.AudioEdit.Tests.Audio;

/// <summary>AudioClip（音のデータ）と AudioClipIo（読み書き）のテスト。</summary>
public sealed class AudioClipTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void 引数の範囲外は例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioClip.FromInterleaved(new float[4], 0, 48000));
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioClip.FromInterleaved(new float[4], 1, 0));
        Assert.Throws<ArgumentNullException>(() => AudioClip.FromStereo(null!));
    }

    [Fact]
    public void モノラルは左右に同じ値_48kHzはそのまま()
    {
        AudioClip clip = AudioClip.FromInterleaved(new[] { 0.1f, 0.2f, 0.3f }, 1, 48000);
        Assert.Equal(3, clip.FrameCount);
        Assert.Equal(0.2f, clip.Get(1, 0));
        Assert.Equal(0.2f, clip.Get(1, 1));
        Assert.False(clip.IsTruncated);
        Assert.Equal(3.0 / 48000, clip.DurationSeconds, 9);
    }

    [Fact]
    public void 三チャンネル以上は最初の2つを使う()
    {
        AudioClip clip = AudioClip.FromInterleaved(new[] { 0.1f, 0.2f, 0.9f, 0.4f, 0.5f, 0.9f }, 3, 48000);
        Assert.Equal(2, clip.FrameCount);
        Assert.Equal(0.4f, clip.Get(1, 0));
        Assert.Equal(0.5f, clip.Get(1, 1));
    }

    [Fact]
    public void 周波数が違えば48kHzへ変換する()
    {
        // 24kHz の 0,1,2,3 → 48kHz では倍の長さで、間は補間される
        AudioClip clip = AudioClip.FromInterleaved(new[] { 0f, 1f, 2f, 3f }, 1, 24000);
        Assert.Equal(8, clip.FrameCount);
        Assert.Equal(0.5f, clip.Get(1, 0), 5);
        Assert.Equal(3f, clip.Get(7, 1), 5);
    }

    [Fact]
    public void 上限を超えたら切る_変換ありとなし()
    {
        int over = AudioClip.MaxFrames + 10;
        AudioClip direct = AudioClip.FromStereo(new float[over * 2]);
        Assert.True(direct.IsTruncated);
        Assert.Equal(AudioClip.MaxFrames, direct.FrameCount);

        // 24kHz で上限の半分＋α → 48kHz で上限を超える
        AudioClip converted = AudioClip.FromInterleaved(new float[AudioClip.MaxFrames / 2 + 100], 1, 24000);
        Assert.True(converted.IsTruncated);
        Assert.Equal(AudioClip.MaxFrames, converted.FrameCount);
    }

    [Fact]
    public void 端数のサンプルは捨てる()
    {
        AudioClip clip = AudioClip.FromStereo(new[] { 0.1f, 0.2f, 0.3f });
        Assert.Equal(1, clip.FrameCount);
        Assert.Equal(2, clip.AsSpan().Length);
    }

    [Fact]
    public void 無音と範囲外の値()
    {
        AudioClip clip = AudioClip.Silence(10);
        Assert.Equal(10, clip.FrameCount);
        Assert.Equal(0, AudioClip.Silence(-5).FrameCount);
        Assert.Equal(AudioClip.MaxFrames, AudioClip.Silence(int.MaxValue).FrameCount);

        AudioClip c = TestClips.Constant(4, 0.5f);
        Assert.Equal(0f, c.Get(-1, 0));
        Assert.Equal(0f, c.Get(4, 0));
        Assert.Equal(0.5f, c.Get(0, 5)); // チャンネルは範囲に収める
    }

    [Fact]
    public void モノラル化は左右の平均()
    {
        AudioClip clip = AudioClip.FromInterleaved(new[] { 0.2f, 0.4f, -1f, 1f }, 2, 48000);
        Assert.Equal(new[] { 0.3f, 0f }, clip.ToMono(), new FloatComparer());
    }

    [Fact]
    public void 波形の最大振幅_範囲と区間数()
    {
        AudioClip clip = AudioClip.FromInterleaved(new[] { 0.1f, -0.8f, 0.3f, 0.2f, 2f, 0f }, 1, 48000);

        float[] peaks = clip.ComputePeaks(2);
        Assert.Equal(new[] { 0.8f, 1f }, peaks, new FloatComparer()); // 1 を超えたら 1

        // 区間の数がフレームより多くても、各区間に1フレーム以上入る
        Assert.Equal(12, clip.ComputePeaks(12).Length);

        Assert.Empty(clip.ComputePeaks(0));
        Assert.Empty(clip.ComputePeaks(3, 3, 5));
        Assert.Equal(0.3f, clip.ComputePeaks(2, 3, 1)[0], 5);

        // 範囲は全体に収める（-5～100 → 0～3。最大は 2 → 1）
        Assert.Equal(1f, clip.ComputePeaks(-5, 100, 1)[0], 5);
    }

    [Fact]
    public void WAVの読み書き_24bitで範囲外は収める()
    {
        string path = Path.Combine(_dir.Path, "a.wav");
        AudioClip clip = AudioClip.FromInterleaved(new[] { 0.5f, -0.25f, 2f, -2f }, 2, 48000);
        AudioClipIo.WriteWav(clip, path);

        AudioClip read = new WavAudioClipDecoder().Decode(path);
        Assert.Equal(2, read.FrameCount);
        Assert.Equal(0.5f, read.Get(0, 0), 4);
        Assert.Equal(-0.25f, read.Get(0, 1), 4);
        Assert.Equal(1f, read.Get(1, 0), 4);
        Assert.Equal(-1f, read.Get(1, 1), 4);
        Assert.Contains("*.wav", new WavAudioClipDecoder().DialogFilter);

        Assert.Throws<ArgumentNullException>(() => AudioClipIo.WriteWav(null!, path));
        Assert.Throws<ArgumentException>(() => AudioClipIo.WriteWav(clip, ""));
        Assert.Throws<ArgumentNullException>(() => AudioClipIo.ReadAll(null!));
    }

    [Fact]
    public void 長いデータも4096ごとに書ける()
    {
        string path = Path.Combine(_dir.Path, "b.wav");
        AudioClipIo.WriteWav(TestClips.Constant(5000, 0.25f), path);
        AudioClip read = new WavAudioClipDecoder().Decode(path);
        Assert.Equal(5000, read.FrameCount);
        Assert.Equal(0.25f, read.Get(4999, 1), 4);
    }

    [Fact]
    public void 読み込みは上限と1秒で止める()
    {
        var provider = new EndlessProvider();
        AudioClip clip = AudioClipIo.ReadAll(provider);
        Assert.True(clip.IsTruncated);
        Assert.Equal(AudioClip.MaxFrames, clip.FrameCount);
    }

    /// <summary>無限に音を返す（8kHz モノラルで読み込み量を減らす）。</summary>
    private sealed class EndlessProvider : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(8000, 1);

        public int Read(Span<float> buffer) => buffer.Length;
    }

    private sealed class FloatComparer : IEqualityComparer<float>
    {
        public bool Equals(float x, float y) => Math.Abs(x - y) < 1e-5f;

        public int GetHashCode(float obj) => 0;
    }
}
