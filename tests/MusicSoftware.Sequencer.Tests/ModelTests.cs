using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>データ構造（SequencerProject / NoteEvent / LoopRange）のテスト。</summary>
public class ModelTests
{
    [Fact]
    public void 新規作成_トラック1つ_テンポ120_4分の4()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        Assert.Single(p.Tracks);
        Assert.Equal("トラック 1", p.Tracks[0].Name);
        Assert.Equal(120, p.Tempo);
        Assert.Equal(4, p.Numerator);
        Assert.Equal(4, p.Denominator);
        Assert.Equal(480, p.TicksPerQuarter);
        Assert.Equal(2, p.Version);
    }

    [Theory]
    [InlineData(4, 4, 480, 1920)]
    [InlineData(3, 4, 480, 1440)]
    [InlineData(6, 8, 240, 1440)]
    [InlineData(2, 2, 960, 1920)]
    public void 拍と小節のティック数(int num, int den, long beat, long bar)
    {
        var p = new SequencerProject { Numerator = num, Denominator = den };
        Assert.Equal(beat, p.TicksPerBeat);
        Assert.Equal(bar, p.TicksPerBar);
    }

    [Fact]
    public void 終わりのティック_ノートなしは0()
    {
        Assert.Equal(0, SequencerProject.CreateDefault().EndTick);
    }

    [Fact]
    public void 終わりのティック_全トラックの最大()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        p.Tracks.Add(new SequencerTrack());
        p.Tracks[1].Notes.Add(new NoteEvent(960, 240, 62, 100));
        Assert.Equal(1200, p.EndTick);
    }

    [Theory]
    [InlineData(10, 20)]
    [InlineData(20, 20)]
    [InlineData(150, 150)]
    [InlineData(300, 300)]
    [InlineData(500, 300)]
    public void テンポの丸め(double input, double expected)
    {
        Assert.Equal(expected, SequencerProject.ClampTempo(input));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(8, true)]
    [InlineData(16, true)]
    [InlineData(32, false)]
    public void 拍子の分母の判定(int den, bool expected)
    {
        Assert.Equal(expected, SequencerProject.IsValidDenominator(den));
    }

    [Fact]
    public void ノート_複製と写し()
    {
        var n = new NoteEvent(10, 20, 30, 40);
        NoteEvent c = n.Clone();
        Assert.NotSame(n, c);
        Assert.Equal((10L, 20L, 30, 40), (c.StartTick, c.LengthTicks, c.Note, c.Velocity));
        Assert.Equal(30, c.EndTick);
        var d = new NoteEvent();
        Assert.Equal(100, d.Velocity);
        d.CopyFrom(n);
        Assert.Equal((10L, 20L, 30, 40), (d.StartTick, d.LengthTicks, d.Note, d.Velocity));
    }

    [Theory]
    [InlineData(true, 0, 100, true)]
    [InlineData(true, 100, 100, false)]
    [InlineData(true, 200, 100, false)]
    [InlineData(false, 0, 100, false)]
    public void ループ_有効の判定(bool enabled, long start, long end, bool expected)
    {
        var loop = new LoopRange { Enabled = enabled, StartTick = start, EndTick = end };
        Assert.Equal(expected, loop.IsActive);
    }

    [Fact]
    public void トラックの既定値()
    {
        var t = new SequencerTrack();
        Assert.Equal(0.8f, t.Volume);
        Assert.Equal(0.5f, t.Pan);
        Assert.False(t.Mute);
        Assert.False(t.Solo);
        Assert.False(t.IsDrum);
        Assert.Null(t.InstrumentPreset);
        Assert.Equal(1920 * 4, new LoopRange().EndTick);
    }
}
