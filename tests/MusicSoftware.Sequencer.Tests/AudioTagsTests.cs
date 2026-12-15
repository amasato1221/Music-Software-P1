using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>AudioTags・AudioTagWriter（曲名・作者名の書き込み、Issue #179）のテスト。</summary>
public sealed class AudioTagsTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Wav(string name = "a.wav")
    {
        string path = _dir.File(name);
        using (var writer = new WaveFileWriter(path, new WaveFormat(44100, 16, 2)))
        {
            writer.Write(new byte[4410 * 4], 0, 4410 * 4);
        }

        return path;
    }

    private string Aiff()
    {
        string path = _dir.File("a.aiff");
        using (var writer = new AiffFileWriter(path, new WaveFormat(44100, 16, 2)))
        {
            writer.Write(new byte[4410 * 4], 0, 4410 * 4);
        }

        return path;
    }

    /// <summary>無音の MPEG-1 Layer III（128kbps・44.1kHz）のフレームを並べた MP3。</summary>
    private string Mp3()
    {
        string path = _dir.File("a.mp3");
        const int frameBytes = 417; // 144×128000/44100
        var data = new byte[frameBytes * 20];
        for (int f = 0; f < 20; f++)
        {
            int o = f * frameBytes;
            data[o] = 0xFF;
            data[o + 1] = 0xFB;
            data[o + 2] = 0x90;
            data[o + 3] = 0x64;
        }

        File.WriteAllBytes(path, data);
        return path;
    }

    private static (string? Title, string? Artist) Read(string path)
    {
        using TagLib.File file = TagLib.File.Create(path);
        return (file.Tag.Title, file.Tag.FirstPerformer);
    }

    // IsEmpty：曲名が空 かつ 作者名が空（複数条件網羅。空白だけも空とみなす）
    [Theory]
    [InlineData(null, null, true)]
    [InlineData("", " ", true)]
    [InlineData("曲", null, false)]
    [InlineData(null, "作者", false)]
    [InlineData("曲", "作者", false)]
    public void 空かどうか(string? title, string? artist, bool expected) => Assert.Equal(expected, new AudioTags(title, artist).IsEmpty);

    [Fact]
    public void ステム用の情報()
    {
        Assert.Equal(new AudioTags("夏の歌（ドラム）", "あ"), new AudioTags(" 夏の歌 ", "あ").ForStem("ドラム"));
        Assert.Equal(new AudioTags(null, "あ"), new AudioTags("  ", "あ").ForStem("ドラム"));
        Assert.Equal(new AudioTags(null, null), new AudioTags(null, null).ForStem("ドラム"));
    }

    [Fact]
    public void 書かないとき()
    {
        Assert.Throws<ArgumentNullException>(() => AudioTagWriter.Write(null!, new AudioTags("a", "b")));
        string path = Wav();
        byte[] before = File.ReadAllBytes(path);
        Assert.False(AudioTagWriter.Write(path, null));
        Assert.False(AudioTagWriter.Write(path, new AudioTags(" ", "")));
        Assert.Equal(before, File.ReadAllBytes(path)); // 触らない
    }

    [Fact]
    public void WAVに曲名と作者名を書く_INFOとID3の両方()
    {
        string path = Wav();
        Assert.True(AudioTagWriter.Write(path, new AudioTags(" 夏の歌 ", " マサ ")));
        Assert.Equal(("夏の歌", "マサ"), Read(path));
        using (TagLib.File file = TagLib.File.Create(path))
        {
            Assert.True(file.TagTypes.HasFlag(TagLib.TagTypes.RiffInfo));
            Assert.True(file.TagTypes.HasFlag(TagLib.TagTypes.Id3v2));
        }

        // タグを書いても音は読める
        using var reader = new WaveFileReader(path);
        Assert.Equal(44100, reader.WaveFormat.SampleRate);
        Assert.Equal(4410, reader.SampleCount);
    }

    [Fact]
    public void AIFFに書く()
    {
        string path = Aiff();
        Assert.True(AudioTagWriter.Write(path, new AudioTags("曲", "作者")));
        Assert.Equal(("曲", "作者"), Read(path));
        using var reader = new AiffFileReader(path);
        Assert.Equal(44100, reader.WaveFormat.SampleRate);
    }

    [Fact]
    public void MP3に書く_曲名だけと作者名だけ()
    {
        string path = Mp3();
        Assert.True(AudioTagWriter.Write(path, new AudioTags("曲だけ", null)));
        Assert.Equal(("曲だけ", (string?)null), Read(path));

        string other = Mp3();
        Assert.True(AudioTagWriter.Write(other, new AudioTags(null, "作者だけ")));
        Assert.Equal(((string?)null, "作者だけ"), Read(other));
    }

    [Fact]
    public void 読めない形式と壊れたファイルは書けない()
    {
        string unknown = _dir.File("a.xyz");
        File.WriteAllBytes(unknown, new byte[100]);
        Assert.False(AudioTagWriter.Write(unknown, new AudioTags("曲", "作者")));

        string broken = _dir.File("b.wav");
        File.WriteAllBytes(broken, new byte[100]);
        Assert.False(AudioTagWriter.Write(broken, new AudioTags("曲", "作者")));
    }

    [Theory]
    [InlineData(".wav", 2)]
    [InlineData(".WAV", 2)]
    [InlineData(".aiff", 1)]
    [InlineData(".mp3", 1)]
    public void 拡張子ごとのタグの種類(string extension, int count) => Assert.Equal(count, AudioTagWriter.TypesFor(extension).Count);
}
