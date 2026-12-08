using MusicSoftware.Browser.Preview;
using MusicSoftware.Browser.Tests.Fakes;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Tests;

/// <summary>試聴のフレーズ（PhraseSampleProvider）。楽器は 1000Hz・2ch の偽物（1フレーム=2サンプル）。</summary>
public class PhraseSampleProviderTests
{
    [Fact]
    public void Read_FiresNotesAtExactFramesAndEnds()
    {
        var synth = new FakeSynth("p");
        // 1音 0.1 秒 = 100 フレーム、離すのは 90 フレーム目、余韻 0.05 秒 = 50 フレーム → 全体 250 フレーム
        var phrase = new PhraseSampleProvider(synth, new[] { 60, 64 }, 0.1, 0.05);
        var buffer = new float[64];
        int total = 0;
        int read;
        while ((read = phrase.Read(buffer)) > 0)
        {
            total += read;
        }

        Assert.Equal(500, total);
        Assert.True(phrase.IsFinished);
        Assert.Equal(synth.WaveFormat, phrase.WaveFormat);
        Assert.Equal(new[] { "on60@0", "off60@90", "on64@100", "off64@190", "alloff@250", "alloff@250" }, synth.Events);
    }

    [Fact]
    public void Read_StopsEarlyWhenSynthReturnsLess()
    {
        var synth = new FakeSynth("p") { ReadLimit = 6 };
        var phrase = new PhraseSampleProvider(synth, new[] { 60 }, 0.1, 0);
        Assert.Equal(6, phrase.Read(new float[64]));
        Assert.False(phrase.IsFinished);
    }

    [Fact]
    public void Read_EmptyPhraseAndTinyNote()
    {
        var empty = new PhraseSampleProvider(new FakeSynth("p"), Array.Empty<int>(), 0.1, 0);
        Assert.Equal(0, empty.Read(new float[8]));

        // 1音が1フレームより短いときも1フレームとして扱い、離す合図は出さない（最後に全部止める）
        var synth = new FakeSynth("p");
        var tiny = new PhraseSampleProvider(synth, new[] { 60, 62 }, 0.0001, 0);
        Assert.Equal(4, tiny.Read(new float[8]));
        Assert.Equal(new[] { "on60@0", "on62@1", "alloff@2" }, synth.Events);
    }

    [Fact]
    public void Constructor_Validates()
    {
        var synth = new FakeSynth("p");
        Assert.Throws<ArgumentNullException>(() => new PhraseSampleProvider(null!, new[] { 60 }));
        Assert.Throws<ArgumentNullException>(() => new PhraseSampleProvider(synth, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhraseSampleProvider(synth, new[] { 60 }, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhraseSampleProvider(synth, new[] { 60 }, 0.1, -1));
    }
}

/// <summary>試聴（AssetPreviewer）。</summary>
public class AssetPreviewerTests
{
    private readonly FakeAudioOutput _output = new();
    private readonly FakeSynthFactory _instruments = new();
    private readonly FakeOpener _opener = new();

    private AssetPreviewer Create() => new(_output, _instruments, _opener);

    /// <summary>音声なら場所、それ以外は音色名があれば試聴できる（判定条件網羅）。</summary>
    [Theory]
    [InlineData(AssetKind.Loop, "/a.wav", null, true)]
    [InlineData(AssetKind.OneShot, null, "x", false)]
    [InlineData(AssetKind.SynthPreset, null, "x", true)]
    [InlineData(AssetKind.EffectPreset, null, null, false)]
    public void CanPreview(AssetKind kind, string? path, string? preset, bool expected) =>
        Assert.Equal(expected, AssetPreviewer.CanPreview(kind, path, preset));

    [Fact]
    public void PlayFile_ReplacesPreviousSound()
    {
        AssetPreviewer previewer = Create();
        previewer.PlayFile("/a.wav");
        previewer.PlayFile("/b.wav");

        Assert.True(previewer.HasSound);
        Assert.Single(_output.Sources);
        Assert.True(_opener.Owners[0].Disposed);
        Assert.False(_opener.Owners[1].Disposed);

        previewer.Dispose();
        Assert.False(previewer.HasSound);
        Assert.Empty(_output.Sources);
        Assert.True(_opener.Owners[1].Disposed);
        previewer.Stop();
    }

    [Fact]
    public void PlayFile_OutputFails_DisposesFile()
    {
        _output.Fail = true;
        AssetPreviewer previewer = Create();
        Assert.Throws<InvalidOperationException>(() => previewer.PlayFile("/a.wav"));
        Assert.True(_opener.Owners[0].Disposed);
        Assert.False(previewer.HasSound);
    }

    [Fact]
    public void PlayFile_OpenFails_Throws()
    {
        _opener.Error = new IOException("x");
        Assert.Throws<IOException>(() => Create().PlayFile("/a.wav"));
        Assert.Throws<ArgumentException>(() => Create().PlayFile(" "));
    }

    [Fact]
    public void PlayInstrument_CreatesSynthAndStopDisposesIt()
    {
        AssetPreviewer previewer = Create();
        previewer.PlayInstrument("ベース", AssetPreviewer.SynthPhrase);

        FakeSynth synth = Assert.Single(_instruments.Created);
        Assert.Equal("ベース", synth.PresetName);
        Assert.IsType<PhraseSampleProvider>(Assert.Single(_output.Sources));

        previewer.Stop();
        Assert.True(synth.Disposed);
        Assert.Equal(1, _output.Removed);
    }

    [Fact]
    public void PlayInstrument_OutputFails_DisposesSynth()
    {
        _output.Fail = true;
        Assert.Throws<InvalidOperationException>(() => Create().PlayInstrument("x", AssetPreviewer.KitPhrase));
        Assert.True(_instruments.Created[0].Disposed);
        Assert.Throws<ArgumentException>(() => Create().PlayInstrument("", AssetPreviewer.KitPhrase));
        Assert.Throws<ArgumentNullException>(() => Create().PlayInstrument("x", null!));
    }

    [Fact]
    public void Constructor_Validates()
    {
        Assert.Throws<ArgumentNullException>(() => new AssetPreviewer(null!, _instruments, _opener));
        Assert.Throws<ArgumentNullException>(() => new AssetPreviewer(_output, null!, _opener));
        Assert.Throws<ArgumentNullException>(() => new AssetPreviewer(_output, _instruments, null!));
    }

    [Fact]
    public void WavFileOpener_OpensWavAndFailsOnBroken()
    {
        using var dir = new TempDir();
        OpenedAudio audio = new WavFileOpener().Open(dir.Wav("a.wav", 0.1));
        Assert.Equal(1, audio.Provider.WaveFormat.Channels);
        audio.Owner.Dispose();
        Assert.ThrowsAny<Exception>(() => new WavFileOpener().Open(dir.File("b.wav", 8)));

        // 読めるが変換できない形式（μ-law）は、開いたファイルを閉じてから例外を出す
        string mulaw = Path.Combine(dir.Path, "mulaw.wav");
        using (var writer = new NAudio.Wave.WaveFileWriter(mulaw, NAudio.Wave.WaveFormat.CreateMuLawFormat(8000, 1)))
        {
            writer.Write(new byte[80], 0, 80);
        }

        Assert.Throws<ArgumentException>(() => new WavFileOpener().Open(mulaw));
        File.Delete(mulaw);
    }
}

/// <summary>プレイヤーへの読み込み先（PlaylistAssetTarget）。</summary>
public class PlaylistAssetTargetTests
{
    [Fact]
    public void AudioIsEnqueuedAndPlayed()
    {
        var sink = new FakePlaylistSink();
        var target = new PlaylistAssetTarget(sink);

        Assert.Equal("player", target.ModeId);
        Assert.Equal("プレイヤーで再生", target.GetLoadLabel(AssetKind.LongAudio));
        Assert.Null(target.GetLoadLabel(AssetKind.SynthPreset));
        Assert.True(target.LoadAsset(new AssetReference(AssetKind.Loop, "a", "/a.wav")));
        Assert.False(target.LoadAsset(new AssetReference(AssetKind.Loop, "a", null)));
        Assert.Equal(new[] { "/a.wav" }, Assert.Single(sink.Calls).Files);
        Assert.True(sink.Calls[0].PlayNow);
        Assert.Throws<ArgumentNullException>(() => target.LoadAsset(null!));
        Assert.Throws<ArgumentNullException>(() => new PlaylistAssetTarget(null!));
    }
}
