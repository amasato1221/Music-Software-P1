using MusicSoftware.Player.Separation.Slicing;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests.Separation.Slicing;

/// <summary>切り出した音の読み書きとフェード。</summary>
public sealed class SliceAudioTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "slice-audio-tests-" + Guid.NewGuid().ToString("N"));

    public SliceAudioTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void フェードは両端を0にし中ほどは変えない_元は変えない()
    {
        var audio = new SliceAudio(Enumerable.Repeat(1f, 2000 * 2).ToArray(), 44100, 2);

        SliceAudio faded = audio.WithFades();

        Assert.Equal(0f, faded.Samples[0]);
        Assert.Equal(0f, faded.Samples[1]);
        Assert.Equal(0f, faded.Samples[^1]);
        Assert.Equal(0f, faded.Samples[^2]);
        // 始まりのフェードは 2ms（88 フレーム）
        Assert.Equal(0.5f, faded.Samples[44 * 2], 2);
        Assert.Equal(1f, faded.Samples[1000 * 2]);
        Assert.All(audio.Samples, v => Assert.Equal(1f, v));
        Assert.Equal(2000, faded.Frames);
    }

    [Fact]
    public void 短い音はフェードを半分までにする()
    {
        var audio = new SliceAudio(Enumerable.Repeat(1f, 100).ToArray(), 44100, 1);

        SliceAudio faded = audio.WithFades();

        // 始まり（88 フレーム）も終わり（441 フレーム）も半分の 50 フレームまで
        Assert.Equal(0f, faded.Samples[0]);
        Assert.Equal(0.98f, faded.Samples[49], 3);
        Assert.Equal(0.98f, faded.Samples[50], 3);
        Assert.Equal(0f, faded.Samples[99]);
    }

    [Fact]
    public void 試聴の音は最後まで一度だけ鳴る()
    {
        var audio = new SliceAudio([0.1f, 0.2f, 0.3f, 0.4f], 22050, 2);
        ISampleProvider provider = audio.ToProvider();
        Assert.Equal(22050, provider.WaveFormat.SampleRate);
        Assert.Equal(2, provider.WaveFormat.Channels);

        var buffer = new float[3];
        Assert.Equal(3, provider.Read(buffer));
        Assert.Equal([0.1f, 0.2f, 0.3f], buffer);
        Assert.Equal(1, provider.Read(buffer));
        Assert.Equal(0.4f, buffer[0]);
        Assert.Equal(0, provider.Read(buffer));
    }

    [Fact]
    public void WAVに書いて一部を読み戻せる_範囲はファイルの長さに収める()
    {
        float[] samples = Enumerable.Range(0, 1000).SelectMany(i => new[] { i / 1000f, -i / 1000f }).ToArray();
        string path = Path.Combine(_folder, "a.wav");
        using (var stream = new FileStream(path, FileMode.Create))
        {
            new SliceAudio(samples, 1000, 2).WriteWav(stream);
            // ストリームは閉じない
            Assert.True(stream.CanWrite);
        }

        SliceAudio middle = SliceAudio.Read(path, 0.1, 0.2);
        Assert.Equal(1000, middle.SampleRate);
        Assert.Equal(2, middle.Channels);
        Assert.Equal(100, middle.Frames);
        Assert.Equal(0.1f, middle.Samples[0], 3);
        Assert.Equal(-0.1f, middle.Samples[1], 3);

        SliceAudio clamped = SliceAudio.Read(path, -1, 5);
        Assert.Equal(1000, clamped.Frames);

        SliceAudio empty = SliceAudio.Read(path, 3, 2);
        Assert.Equal(0, empty.Frames);

        Assert.Throws<ArgumentException>(() => SliceAudio.Read(" ", 0, 1));
        Assert.Throws<ArgumentNullException>(() => new SliceAudio([], 1, 1).WriteWav(null!));
    }

    [Fact]
    public void 分析用にモノラル441kHzで読む()
    {
        string path = Path.Combine(_folder, "m.wav");
        using (var stream = new FileStream(path, FileMode.Create))
        {
            new SliceAudio(Enumerable.Repeat(0.5f, 44100 * 2).ToArray(), 44100, 2).WriteWav(stream);
        }

        float[] mono = SliceAudio.ReadMono(path, CancellationToken.None);
        Assert.Equal(44100, mono.Length);
        Assert.Equal(0.5f, mono[100], 3);
    }

    [Fact]
    public void 途中で切れたWAVも読める()
    {
        string path = Path.Combine(_folder, "cut.wav");
        using (var stream = new FileStream(path, FileMode.Create))
        {
            new SliceAudio(Enumerable.Repeat(0.5f, 1000).ToArray(), 1000, 1).WriteWav(stream);
        }

        // 終わりの 400 バイト（100 フレーム）を削る（ヘッダーの長さはそのまま）
        using (var stream = new FileStream(path, FileMode.Open))
        {
            stream.SetLength(stream.Length - 400);
        }

        SliceAudio audio = SliceAudio.Read(path, 0, 1);
        Assert.Equal(900, audio.Frames);
        Assert.Equal(0.5f, audio.Samples[899]);
    }
}
