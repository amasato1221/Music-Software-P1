using MusicSoftware.Audio.SoundFonts;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>ようこそ画面の「サンプル曲を開く」で開く曲（SampleSong）と、開く操作のテスト。</summary>
public sealed class SampleSongTests : IDisposable
{
    private const long Bar = SequencerProject.Ppq * 4;

    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    [Fact]
    public void 曲の形_テンポとトラックとコード()
    {
        SequencerProject song = SampleSong.Create();
        Assert.Equal(SampleSong.Tempo, song.Tempo);
        Assert.Equal(new[] { "キック", "スネア", "ハイハット（閉）", "ピアノ", "ベース", "メロディ" }, song.Tracks.Select(t => t.Name));
        Assert.Equal(SampleSong.Bars, song.ChordTrack.Count);
        Assert.Equal(new[] { "C", "G", "Am", "F", "C", "G", "Am", "F" }, song.ChordTrack.Select(c => c.Name));
        Assert.Equal(Bar * SampleSong.Bars, song.EndTick);           // 8 小節ちょうどで終わる
        Assert.False(song.Loop.Enabled);
        Assert.Equal(Bar * SampleSong.Bars, song.Loop.EndTick);
        Assert.True(song.Tracks.Count <= SequencerProject.MaxTracks);
    }

    [Fact]
    public void ドラムはチャンネルラックの行_音色は内蔵キット()
    {
        SequencerProject song = SampleSong.Create();
        foreach ((SequencerTrack track, int note) in song.Tracks.Take(3).Zip(new[] { 36, 38, 42 }))
        {
            Assert.True(track.IsDrum);
            Assert.Equal(note, track.StepNote);
            Assert.Equal(DrumLibrary.DefaultKitPreset, track.InstrumentPreset);
            Assert.All(track.Notes, n => Assert.Equal(note, n.Note));
        }

        Assert.Equal(SampleSong.Bars * 2, song.Tracks[0].Notes.Count);   // 1・3拍
        Assert.Equal(SampleSong.Bars * 2, song.Tracks[1].Notes.Count);   // 2・4拍
        Assert.Equal(SampleSong.Bars * 8, song.Tracks[2].Notes.Count);   // 8分音符
        Assert.Equal(new[] { 80, 60 }, song.Tracks[2].Notes.Take(2).Select(n => n.Velocity));
    }

    [Fact]
    public void 楽器はGM音源の音色()
    {
        SequencerProject song = SampleSong.Create();
        Assert.Equal(
            new[] { "GM: アコースティックピアノ", "GM: エレキベース(指)", "GM: フルート" },
            song.Tracks.Skip(3).Select(t => t.InstrumentPreset));
        Assert.All(song.Tracks.Skip(3), t => Assert.True(GmPresets.IsGmPreset(t.InstrumentPreset)));
        Assert.All(song.Tracks.Skip(3), t => Assert.False(t.IsDrum));
    }

    [Fact]
    public void ピアノとベースはコードどおり_メロディは後半だけ()
    {
        SequencerProject song = SampleSong.Create();
        SequencerTrack piano = song.Tracks[3];
        SequencerTrack bass = song.Tracks[4];
        SequencerTrack melody = song.Tracks[5];
        Assert.Equal(new[] { 59, 62, 67 }, piano.Notes.Where(n => n.StartTick == Bar).Select(n => n.Note));   // 2 小節目は G
        Assert.Equal(SampleSong.Bars * 4, bass.Notes.Count);
        Assert.All(bass.Notes.Where(n => n.StartTick >= Bar * 3 && n.StartTick < Bar * 4), n => Assert.Equal(41, n.Note));   // 4 小節目は F
        Assert.All(melody.Notes, n => Assert.True(n.StartTick >= Bar * 4));
        Assert.Equal(12, melody.Notes.Count);
    }

    [Fact]
    public void 呼ぶたびに新しい曲_保存して読み直せる()
    {
        SequencerProject a = SampleSong.Create();
        SequencerProject b = SampleSong.Create();
        Assert.NotSame(a, b);
        a.Tracks[0].Notes.Clear();
        Assert.NotEmpty(b.Tracks[0].Notes);

        SequencerProject loaded = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(b));
        Assert.Equal(b.Tracks.Count, loaded.Tracks.Count);
        Assert.Equal(b.Tracks.Sum(t => t.Notes.Count), loaded.Tracks.Sum(t => t.Notes.Count));
        Assert.Equal(b.Tracks.Select(t => t.StepNote), loaded.Tracks.Select(t => t.StepNote));
    }

    [Fact]
    public void 開く_変更がなければ確認せず無題で開く()
    {
        Assert.True(Vm.OpenSampleSong());
        Assert.Empty(_env.Dialogs.Confirms);
        Assert.Equal(6, Vm.Tracks.Count);
        Assert.Null(Vm.Document.FilePath);
        Assert.False(Vm.Document.IsDirty);
        Assert.Equal("開きました：サンプル曲", _env.Status.Messages[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 開く_変更があれば確認する(bool discard)
    {
        Vm.OpenSampleSong();
        Vm.AddTrackCommand.Execute(null);   // 変更する（取り消したら 7 トラックのまま）
        Assert.True(Vm.Document.IsDirty);
        _env.Dialogs.ConfirmResults.Enqueue(discard);
        Assert.Equal(discard, Vm.OpenSampleSong());
        Assert.Equal("「無題」への変更を保存しますか？\n保存しないと変更は失われます。", _env.Dialogs.Confirms[^1]);
        Assert.Equal(discard ? 6 : 7, Vm.Tracks.Count);
    }

    [Fact]
    public void モジュールはサンプル曲の受け口()
    {
        using var module = new SequencerModule(_env.CreateContext());
        ISampleSongHost host = module;
        Assert.True(host.OpenSampleSong());
        Assert.Equal(6, module.Sequencer.Tracks.Count);
    }
}
