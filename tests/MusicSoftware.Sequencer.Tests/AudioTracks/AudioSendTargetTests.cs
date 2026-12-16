using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests.AudioTracks;

/// <summary>ほかのモードの「送る ▾」・ドラッグから音声ファイルを音声トラックとして受け取る（Issue #114）。</summary>
public sealed class AudioSendTargetTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerModule? _module;

    private SequencerModule Module => _module ??= new SequencerModule(_env.CreateContext());

    private IAssetLoadTarget Target => Module;

    private List<SequencerTrack> Tracks => Module.Sequencer.Document.Project.Tracks;

    public void Dispose()
    {
        _module?.Dispose();
        _dir.Dispose();
    }

    private string Wav(string name, double seconds = 1) => AudioTrackTestData.WriteWav(_dir.File(name), seconds);

    [Theory]
    [InlineData(AssetKind.Loop, SequencerModule.AudioLoadLabel)]
    [InlineData(AssetKind.OneShot, SequencerModule.AudioLoadLabel)]
    [InlineData(AssetKind.LongAudio, SequencerModule.AudioLoadLabel)]
    [InlineData(AssetKind.SynthPreset, null)]
    [InlineData(AssetKind.SamplerKit, null)]
    [InlineData(AssetKind.EffectPreset, null)]
    public void 音声だけ受け取る(AssetKind kind, string? label)
    {
        Assert.Equal(ModeIds.Sequencer, Target.ModeId);
        Assert.Equal(label, Target.GetLoadLabel(kind));
    }

    [Fact]
    public void 送られた音声を曲の頭に音声トラックとして置き_テンポは変えない_元に戻せる()
    {
        Module.Sequencer.Tempo = 150;
        string path = Wav("take 1.wav", 2);
        Assert.True(Target.LoadAsset(new AssetReference(AssetKind.LongAudio, "take 1", path)));
        SequencerTrack track = Tracks[^1];
        Assert.True(track.IsAudio);
        Assert.Equal("take 1", track.Name);
        Assert.Equal((path, 0L), (track.Clips[0].FilePath, track.Clips[0].StartTick));
        Assert.Equal(150, Module.Sequencer.Tempo);
        Assert.Contains(_env.Status.Messages, m => m.Contains("トラックを追加しました", StringComparison.Ordinal));
        Assert.True(Module.Sequencer.Undo());
        Assert.Single(Tracks);
    }

    // 判定条件・条件網羅：音声か ×（ファイルの場所がない／空）
    [Theory]
    [InlineData(AssetKind.SynthPreset, "a.wav")]  // 音声でない（場所はある）
    [InlineData(AssetKind.LongAudio, null)]       // 音声だが場所なし
    [InlineData(AssetKind.LongAudio, "")]         // 音声だが場所が空
    [InlineData(AssetKind.SamplerKit, null)]      // どちらも満たさない
    public void 音声ファイルでなければ受け取らない(AssetKind kind, string? path)
    {
        Assert.False(Target.LoadAsset(new AssetReference(kind, "x", path)));
        Assert.Single(Tracks);
    }

    [Fact]
    public void 読めない音声は追加せず_false()
    {
        Assert.False(Target.LoadAsset(new AssetReference(AssetKind.LongAudio, "none", _dir.File("none.wav"))));
        Assert.Single(Tracks);
        Assert.Null(Module.Sequencer.Document.History.UndoName);
    }

    [Fact]
    public void 落とされた複数の音声を1つの操作でまとめて追加する()
    {
        Module.ImportAudioFiles(new[] { Wav("a.wav"), Wav("b.wav") });
        Assert.Equal(new[] { "a", "b" }, Tracks.Skip(1).Select(t => t.Name));
        Assert.True(Module.Sequencer.Undo());
        Assert.Single(Tracks);
    }

    [Fact]
    public void 空なら何もしない_引数の確認()
    {
        Module.ImportAudioFiles(Array.Empty<string>());
        Assert.Single(Tracks);
        Assert.Empty(_env.Status.Messages);
        Assert.Throws<ArgumentNullException>(() => Module.ImportAudioFiles(null!));
        Assert.Throws<ArgumentNullException>(() => Target.LoadAsset(null!));
    }
}
