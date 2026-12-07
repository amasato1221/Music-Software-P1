using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>PlaybackSnapshot のテスト（ミュート・ソロの判定は MCC）。</summary>
public class PlaybackSnapshotTests
{
    // MCC：!mute && (!anySolo || solo) の全組み合わせ（テスト仕様書 表 Q-MCC-1）
    [Theory]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, true)]
    [InlineData(false, false, false, true)]
    public void 鳴らすかの判定_ミュートはソロより優先(bool mute, bool anySolo, bool solo, bool expected)
    {
        Assert.Equal(expected, PlaybackSnapshot.IsAudible(mute, anySolo, solo));
    }

    [Fact]
    public void 作成_引数の確認()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        Assert.Throws<ArgumentNullException>(() => PlaybackSnapshot.Build(null!, Array.Empty<ISynthesizer>()));
        Assert.Throws<ArgumentNullException>(() => PlaybackSnapshot.Build(p, null!));
        Assert.Throws<ArgumentException>(() => PlaybackSnapshot.Build(p, Array.Empty<ISynthesizer>()));
    }

    [Fact]
    public void 作成_イベントは位置順_同じ位置はオフが先_不正なノートは除く()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.AddRange(new[]
        {
            new NoteEvent(480, 480, 60, 127),
            new NoteEvent(0, 480, 60, 200),
            new NoteEvent(0, 0, 61, 100),
            new NoteEvent(-1, 10, 62, 100),
            new NoteEvent(0, 10, -1, 100),
            new NoteEvent(0, 10, 128, 100),
        });
        PlaybackSnapshot s = PlaybackSnapshot.Build(p, new ISynthesizer[] { new FakeSynth() });
        Assert.Equal(4, s.Events.Count);
        Assert.Equal(new ScheduledEvent(0, 0, 60, 1f, true), s.Events[0]);
        Assert.Equal(new ScheduledEvent(480, 0, 60, 0, false), s.Events[1]);
        Assert.Equal(new ScheduledEvent(480, 0, 60, 1f, true), s.Events[2]);
        Assert.Equal(960, s.Events[3].Tick);
        Assert.Equal(960, s.EndTick);
    }

    [Fact]
    public void 作成_ソロとミュートを反映()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks.Add(new SequencerTrack { Solo = true, Volume = 0.3f, Pan = 0.1f });
        PlaybackSnapshot s = PlaybackSnapshot.Build(p, new ISynthesizer[] { new FakeSynth(), new FakeSynth() });
        Assert.False(s.Tracks[0].Audible);
        Assert.True(s.Tracks[1].Audible);
        Assert.Equal(0.3f, s.Tracks[1].Volume);
        Assert.Equal(0.1f, s.Tracks[1].Pan);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void 作成_ループ(bool enabled, bool ignore, bool expected)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Loop = new LoopRange { Enabled = enabled, StartTick = 100, EndTick = 200 };
        PlaybackSnapshot s = PlaybackSnapshot.Build(p, new ISynthesizer[] { new FakeSynth() }, ignore);
        Assert.Equal(expected, s.LoopActive);
        Assert.Equal(100, s.LoopStart);
        Assert.Equal(200, s.LoopEnd);
    }

    [Fact]
    public void 探索_指定位置以上の最初のイベント()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.Add(new NoteEvent(100, 100, 60, 100));
        p.Tracks[0].Notes.Add(new NoteEvent(300, 100, 60, 100));
        PlaybackSnapshot s = PlaybackSnapshot.Build(p, new ISynthesizer[] { new FakeSynth() });
        Assert.Equal(0, s.FindFirstIndex(0));
        Assert.Equal(0, s.FindFirstIndex(100));
        Assert.Equal(1, s.FindFirstIndex(100.5));
        Assert.Equal(2, s.FindFirstIndex(250));
        Assert.Equal(4, s.FindFirstIndex(1000));
        Assert.Empty(PlaybackSnapshot.Empty.Tracks);
        Assert.Equal(0, PlaybackSnapshot.Empty.FindFirstIndex(5));
    }
}
