using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests.AudioTracks;

/// <summary>ほかのモード（パート分離の「音声のまま」）から音声トラックを受け取る。</summary>
public sealed class AudioTrackImportTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    /// <summary>種類は音符だが、シーケンサーが知らない形のトラック（変換の振り分けの残りの道）。</summary>
    private sealed record UnknownNotes(string Name) : ImportedTrack(Name)
    {
        public override TrackImportKind Kind => TrackImportKind.Notes;
    }

    private string Wav(string name, double seconds = 1) => AudioTrackTestData.WriteWav(_dir.File(name), seconds);

    [Fact]
    public void 変換_開始の拍をティックに_負は0_引数の確認()
    {
        AudioTrackSource a = ImportedTrackConverter.ToAudioSource(new AudioTrackImport("ドラム", "d.wav", 2.5), 480);
        Assert.Equal(("ドラム", "d.wav", 1200L), (a.Name, a.FilePath, a.StartTick));
        Assert.Equal(0, ImportedTrackConverter.ToAudioSource(new AudioTrackImport("x", "x.wav", -1), 480).StartTick);
        Assert.Equal(0, ImportedTrackConverter.ToAudioSource(new AudioTrackImport("x", "x.wav"), 480).StartTick);
        Assert.Throws<ArgumentNullException>(() => ImportedTrackConverter.ToAudioSource(null!, 480));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImportedTrackConverter.ToAudioSource(new AudioTrackImport("x", "x.wav"), 0));
    }

    [Fact]
    public void 空かの判定_音声クリップも中身に数える()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        Assert.True(ImportedTrackConverter.IsEmpty(p));
        var audio = new SequencerTrack { Kind = TrackKind.Audio };
        p.Tracks.Add(audio);
        Assert.True(ImportedTrackConverter.IsEmpty(p));
        audio.Clips.Add(new AudioClipRegion("a.wav", 0, 1));
        Assert.False(ImportedTrackConverter.IsEmpty(p));
        audio.Clips.Clear();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 1, 60, 100));
        Assert.False(ImportedTrackConverter.IsEmpty(p));
    }

    [Fact]
    public void 音声のまま受け取る_空の曲ならテンポを合わせ_まとめて元に戻せる()
    {
        TrackImportResult r = Vm.ImportTracks(new TrackImportRequest("曲", 96,
        [
            new AudioTrackImport("ドラム", Wav("drums.wav", 2)),
            new AudioTrackImport("ベース", Wav("bass.wav", 1), 4),
        ]));

        Assert.Equal((2, 0), (r.Added, r.Skipped));
        Assert.Equal("2 個のトラックを追加しました（テンポ 96）。", r.Message);
        List<SequencerTrack> tracks = Vm.Document.Project.Tracks;
        Assert.Equal(3, tracks.Count);
        Assert.All(tracks.Skip(1), t => Assert.True(t.IsAudio));
        Assert.Equal(("ドラム", 0L), (tracks[1].Name, tracks[1].Clips[0].StartTick));
        Assert.Equal(("ベース", 1920L), (tracks[2].Name, tracks[2].Clips[0].StartTick));
        Assert.Equal(2, tracks[1].Clips[0].DurationSeconds, 3);
        Assert.Same(tracks[1], Vm.Document.SelectedTrack);
        Assert.Equal(96, Vm.Tempo);
        Assert.Single(Vm.Player.Snapshot.Tracks[1].Clips);

        Assert.True(Vm.Undo());
        Assert.Single(Vm.Document.Project.Tracks);
        Assert.Equal(120, Vm.Tempo);
    }

    [Fact]
    public void 音声が先にある曲は今のテンポのまま()
    {
        Vm.AddAudioTracks([new AudioTrackSource("", Wav("first.wav"))]);
        TrackImportResult r = Vm.ImportTracks(new TrackImportRequest("曲", 90, [new AudioTrackImport("次", Wav("next.wav"))]));
        Assert.Equal(1, r.Added);
        Assert.Equal(120, Vm.Tempo);
        Assert.Contains("曲のテンポ 120 のまま", r.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void 読めない音声は追加せず数えて理由を添える_音符と混ぜても受け取る()
    {
        TrackImportResult r = Vm.ImportTracks(new TrackImportRequest("曲", 120,
        [
            new NoteTrackImport("ベース", null, false, [new ImportedNote(0, 1, 40, 100)]),
            new AudioTrackImport("ボーカル", _dir.File("none.wav")),
            new AudioTrackImport("ドラム", Wav("drums.wav")),
            new AudioTrackImport("その他", _dir.File("gone.wav")),
        ]));

        Assert.Equal((2, 2), (r.Added, r.Skipped));
        Assert.Contains("読めない音声の 2 個は追加していません（ファイルが見つかりません：none.wav）。", r.Message, StringComparison.Ordinal);
        Assert.Equal(new[] { false, false, true }, Vm.Document.Project.Tracks.Select(t => t.IsAudio));
        Assert.Contains(r.Message, _env.Status.Messages);
    }

    [Fact]
    public void 知らない形のトラックとnullは受け取れない種類として数える()
    {
        TrackImportResult r = Vm.ImportTracks(new TrackImportRequest("曲", 120, [new UnknownNotes("なぞ"), null!]));
        Assert.Equal((0, 2), (r.Added, r.Skipped));
        Assert.Equal("「なぞ」は受け取れない種類のトラックです。", r.Message);
        Assert.Null(Vm.Document.History.UndoName);
    }

    [Fact]
    public void すべて読めなければテンポも履歴も変えない()
    {
        TrackImportResult r = Vm.ImportTracks(new TrackImportRequest("曲", 80, [new AudioTrackImport("x", _dir.File("none.wav"))]));
        Assert.False(r.Succeeded);
        Assert.Equal(120, Vm.Tempo);
        Assert.Null(Vm.Document.History.UndoName);
    }
}
