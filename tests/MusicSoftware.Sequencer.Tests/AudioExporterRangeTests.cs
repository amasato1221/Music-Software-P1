using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>AudioExporter の時間の範囲・周波数・余韻・曲の情報（Issue #179）のテスト。</summary>
public sealed class AudioExporterRangeTests : IDisposable
{
    private const long Bar = 480 * 4; // 120BPM・4/4 で 2秒＝96000 フレーム

    private readonly TempDir _dir = new();
    private readonly FakeMp3Encoder _mp3 = new();

    public void Dispose() => _dir.Dispose();

    private AudioExporter Exporter() => new(new SineSynthFactory(), _mp3) { DitherSeed = 1, TempFolder = _dir.Path };

    private static ExportOptions Options(
        AudioFormat format = AudioFormat.Wav32Float,
        ExportScope scope = ExportScope.Mix,
        MasteringOptions? mastering = null,
        ExportRange? range = null,
        int rate = 48000,
        double tail = 0,
        AudioTags? tags = null) =>
        new(format, 192, false, scope, mastering) { Range = range ?? ExportRange.Whole, SampleRate = rate, TailSeconds = tail, Tags = tags };

    /// <summary>1小節目と3小節目に1小節ずつのノート（4小節＝8秒の曲の3小節分）。</summary>
    private static SequencerProject Song()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 1f;
        p.Tracks[0].Notes.Add(new NoteEvent(0, Bar, 69, 100));
        p.Tracks[0].Notes.Add(new NoteEvent(Bar * 2, Bar, 69, 100));
        return p;
    }

    private static (float[] Data, int Rate) ReadAll(string path)
    {
        using var reader = new WaveFileReader(path);
        var data = new float[reader.SampleCount * reader.WaveFormat.Channels];
        reader.ToSampleProvider().Read(data.AsSpan());
        return (data, reader.WaveFormat.SampleRate);
    }

    private static double Peak(float[] data, int fromFrame, int toFrame)
    {
        double peak = 0;
        for (int i = fromFrame * 2; i < Math.Min(data.Length, toFrame * 2); i++)
        {
            peak = Math.Max(peak, Math.Abs(data[i]));
        }

        return peak;
    }

    private string[] Leftovers() => Directory.GetFiles(_dir.Path).Where(f => f.Contains(".tmp", StringComparison.Ordinal) || Path.GetFileName(f).StartsWith("msseq_", StringComparison.Ordinal)).ToArray();

    [Fact]
    public void 既定の設定は今までと同じ()
    {
        var o = new ExportOptions(AudioFormat.Wav16, 192, true, ExportScope.Mix, null);
        Assert.Equal(ExportRange.Whole, o.Range);
        Assert.Equal(48000, o.SampleRate);
        Assert.Equal(2, o.TailSeconds);
        Assert.Null(o.Tags);
        Assert.Equal(new[] { 44100, 48000 }, ExportOptions.SampleRates);
        Assert.Equal(new[] { 0d, 1, 2, 4, 8 }, ExportOptions.TailChoices);
    }

    [Theory]
    [InlineData(44100, "44.1kHz（CD・配信向け）")]
    [InlineData(48000, "48kHz（動画向け）")]
    [InlineData(96000, "96kHz")]
    public void 周波数の名前(int rate, string label) => Assert.Equal(label, ExportOptions.SampleRateLabel(rate));

    [Theory]
    [InlineData(0, "なし")]
    [InlineData(-1, "なし")]
    [InlineData(1, "1 秒")]
    [InlineData(2.5, "2.5 秒")]
    public void 余韻の名前(double seconds, string label) => Assert.Equal(label, ExportOptions.TailLabel(seconds));

    [Theory]
    [InlineData(ExportRangeKind.Whole, "曲全体")]
    [InlineData(ExportRangeKind.Loop, "ループ範囲")]
    [InlineData(ExportRangeKind.Bars, "小節で指定")]
    public void 範囲の名前(ExportRangeKind kind, string label) => Assert.Equal(label, ExportOptions.LabelOf(kind));

    [Fact]
    public void フレーム数_範囲と余韻()
    {
        SequencerProject p = Song();
        Assert.Equal(96000 * 3, AudioExporter.CalculateFrames(p, ExportRange.Whole, 0));
        Assert.Equal((96000 * 3) + 96000, AudioExporter.CalculateFrames(p, ExportRange.Whole, 2));
        Assert.Equal(96000 + 48000, AudioExporter.CalculateFrames(p, ExportRange.Bars(2, 2), 1));
        Assert.Equal(96000 * 3, AudioExporter.CalculateFrames(p, ExportRange.Whole, double.NaN)); // 数でない余韻は 0
        Assert.Equal(96000 * 3, AudioExporter.CalculateFrames(p, ExportRange.Whole, -3));
        p.Loop = new LoopRange { StartTick = 480, EndTick = 960 };
        Assert.Equal(24000, AudioExporter.CalculateFrames(p, ExportRange.Loop, 0));
        Assert.Throws<ArgumentNullException>(() => AudioExporter.CalculateFrames(null!, ExportRange.Whole, 0));
        Assert.Throws<ArgumentNullException>(() => AudioExporter.CalculateFrames(p, null!, 0));
        p.Loop = new LoopRange { StartTick = 960, EndTick = 960 };
        Assert.Throws<ArgumentException>(() => AudioExporter.CalculateFrames(p, ExportRange.Loop, 0));
        Assert.Throws<ArgumentException>(() => AudioExporter.CalculateFrames(p, ExportRange.Bars(3, 1), 0));
    }

    [Fact]
    public void 小節で指定_その範囲の音だけ()
    {
        // 2～3小節目：2小節目は無音、3小節目にノート
        string path = _dir.File("a.wav");
        MixExportResult r = Exporter().ExportMix(Song(), path, Options(range: ExportRange.Bars(2, 3)), null, default);
        Assert.Equal(96000 * 2, r.Frames);
        (float[] data, int rate) = ReadAll(path);
        Assert.Equal(48000, rate);
        Assert.Equal(96000 * 2 * 2, data.Length);
        Assert.True(Peak(data, 0, 90000) < 1e-4);         // 2小節目
        Assert.True(Peak(data, 100000, 180000) > 0.1);    // 3小節目
    }

    [Fact]
    public void 範囲の後のノートは鳴らさない_余韻は残す()
    {
        // 1小節目だけ＋余韻1秒：3小節目のノートは入らない
        string path = _dir.File("a.wav");
        Exporter().ExportMix(Song(), path, Options(range: ExportRange.Bars(1, 1), tail: 1), null, default);
        (float[] data, _) = ReadAll(path);
        Assert.Equal((96000 + 48000) * 2, data.Length);
        Assert.True(Peak(data, 1000, 90000) > 0.1);
        Assert.True(Peak(data, 100000, 144000) < 1e-4); // 余韻の間に次のノートは鳴らない
    }

    [Fact]
    public void ループ範囲_オフでも書き出せる()
    {
        SequencerProject p = Song();
        p.Loop = new LoopRange { Enabled = false, StartTick = Bar * 2, EndTick = Bar * 3 };
        string path = _dir.File("a.wav");
        MixExportResult r = Exporter().ExportMix(p, path, Options(range: ExportRange.Loop), null, default);
        Assert.Equal(96000, r.Frames);
        Assert.True(Peak(ReadAll(path).Data, 1000, 90000) > 0.1);
    }

    [Fact]
    public void 使えない範囲は書く前に断る()
    {
        string path = _dir.File("a.wav");
        SequencerProject noLoop = Song();
        noLoop.Loop = new LoopRange { Enabled = true, StartTick = 960, EndTick = 960 };
        Assert.Throws<ArgumentException>(() => Exporter().ExportMix(noLoop, path, Options(range: ExportRange.Loop), null, default));
        Assert.Throws<ArgumentException>(() => Exporter().ExportStems(Song(), _dir.Path, "s", Options(range: ExportRange.Bars(0, 1)), null, default));
        Assert.Throws<ArgumentNullException>(() => Exporter().ExportMix(Song(), path, Options() with { Range = null! }, null, default));
        Assert.False(File.Exists(path));
        Assert.Empty(Leftovers());
    }

    [Theory]
    [InlineData(22050)]
    [InlineData(96000)]
    public void 選べない周波数は断る(int rate) =>
        Assert.Throws<ArgumentException>(() => Exporter().ExportMix(Song(), _dir.File("a.wav"), Options(rate: rate), null, default));

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void おかしな余韻は断る(double tail) =>
        Assert.Throws<ArgumentException>(() => Exporter().ExportMix(Song(), _dir.File("a.wav"), Options(tail: tail), null, default));

    [Theory]
    [InlineData(AudioFormat.Wav16)]
    [InlineData(AudioFormat.Wav24)]
    [InlineData(AudioFormat.Wav32Float)]
    public void 周波数44_1kHz_WAV(AudioFormat format)
    {
        string path = _dir.File("a.wav");
        MixExportResult r = Exporter().ExportMix(Song(), path, Options(format, range: ExportRange.Bars(1, 1), rate: 44100), null, default);
        Assert.Equal(88200, r.Frames);
        Assert.Equal(44100, r.SampleRate);
        (float[] data, int rate) = ReadAll(path);
        Assert.Equal(44100, rate);
        Assert.Equal(88200 * 2, data.Length);
        Assert.True(Peak(data, 1000, 80000) > 0.1);
    }

    [Fact]
    public void 周波数44_1kHz_AIFF()
    {
        string path = _dir.File("a.aiff");
        MixExportResult r = Exporter().ExportMix(Song(), path, Options(AudioFormat.Aiff24, range: ExportRange.Bars(1, 1), rate: 44100), null, default);
        Assert.Equal(88200, r.Frames);
        using var reader = new AiffFileReader(path);
        Assert.Equal(44100, reader.WaveFormat.SampleRate);
    }

    [Fact]
    public void 周波数44_1kHz_MP3は変換前のWAVも44_1kHz()
    {
        string path = _dir.File("a.mp3");
        Exporter().ExportMix(Song(), path, Options(AudioFormat.Mp3, range: ExportRange.Bars(1, 1), rate: 44100), null, default);
        Assert.Single(_mp3.Calls);
        using var reader = new WaveFileReader(path); // 偽物は WAV をそのまま写す
        Assert.Equal(44100, reader.WaveFormat.SampleRate);
        Assert.Equal(16, reader.WaveFormat.BitsPerSample);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public void マスタリング補助と範囲と周波数()
    {
        string path = _dir.File("a.wav");
        var mastering = new MasteringOptions(MasteringCharacter.Balanced, 1, -14);
        MixExportResult r = Exporter().ExportMix(Song(), path, Options(mastering: mastering, range: ExportRange.Bars(3, 3), rate: 44100, tags: new AudioTags("曲", null)), null, default);
        Assert.Equal(88200, r.Frames);
        Assert.Equal(44100, r.SampleRate);
        Assert.True(r.TagsWritten);
        Assert.NotNull(r.Plan);
        Assert.False(r.Before.IsSilent);
        Assert.Equal(44100, ReadAll(path).Rate);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public void 曲の情報_ミックス()
    {
        string path = _dir.File("a.wav");
        MixExportResult r = Exporter().ExportMix(Song(), path, Options(AudioFormat.Wav16, tags: new AudioTags("夏の歌", "マサ")), null, default);
        Assert.True(r.TagsWritten);
        using TagLib.File file = TagLib.File.Create(path);
        Assert.Equal(("夏の歌", "マサ"), (file.Tag.Title, file.Tag.FirstPerformer));

        // 書く情報がなければ false
        MixExportResult none = Exporter().ExportMix(Song(), _dir.File("b.wav"), Options(), null, default);
        Assert.False(none.TagsWritten);
        Assert.Equal(48000, none.SampleRate);
    }

    [Fact]
    public void ステム_範囲と周波数と曲の情報()
    {
        SequencerProject p = Song();
        p.Tracks.Add(new SequencerTrack { Name = "ベース", Volume = 1f });
        p.Tracks[1].Notes.Add(new NoteEvent(Bar, Bar, 45, 100));
        IReadOnlyList<string> files = Exporter().ExportStems(p, _dir.Path, "夏", Options(scope: ExportScope.Stems, range: ExportRange.Bars(2, 2), rate: 44100, tags: new AudioTags("夏の歌", "マサ")), null, default);
        Assert.Equal(2, files.Count);
        (float[] first, int rate) = ReadAll(files[0]);
        Assert.Equal(44100, rate);
        Assert.Equal(88200 * 2, first.Length);
        Assert.True(Peak(first, 0, 88200) < 1e-4);                 // 1トラック目は2小節目に音がない
        Assert.True(Peak(ReadAll(files[1]).Data, 1000, 80000) > 0.1); // ベースは2小節目に音がある
        using TagLib.File tag = TagLib.File.Create(files[1]);
        Assert.Equal(("夏の歌（ベース）", "マサ"), (tag.Tag.Title, tag.Tag.FirstPerformer));
        Assert.Empty(Leftovers());
    }

    [Fact]
    public void 曲全体で余韻なし_音がない曲は0フレーム()
    {
        string path = _dir.File("a.wav");
        MixExportResult r = Exporter().ExportMix(SequencerProject.CreateDefault(), path, Options(rate: 44100), null, default);
        Assert.Equal(0, r.Frames);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void 範囲を渡さなければ曲全体と余韻2秒()
    {
        long frames = Exporter().Render(Song(), null, _ => { }, null, default);
        Assert.Equal((96000 * 3) + 96000, frames);
    }

    [Fact]
    public void 試聴の解析は今までどおり曲全体と余韻2秒()
    {
        using RenderedMix mix = Exporter().RenderForMastering(Song(), null, default);
        using var reader = new WaveFileReader(mix.Path);
        Assert.Equal((96000 * 3) + 96000, reader.SampleCount);
    }
}
