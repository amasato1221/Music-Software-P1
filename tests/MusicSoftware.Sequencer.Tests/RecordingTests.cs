using MusicSoftware.Sequencer.Recording;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>MidiRecorder と PcKeyboardMap のテスト。</summary>
public class RecordingTests
{
    [Fact]
    public void 録音していないときは記録しない()
    {
        var r = new MidiRecorder();
        Assert.False(r.IsRecording);
        r.NoteOn(60, 100, 0);
        r.NoteOff(60, 10);
        Assert.Empty(r.Stop(20));
    }

    [Fact]
    public void 押して離すと1つのノート()
    {
        var r = new MidiRecorder();
        r.Start();
        Assert.True(r.IsRecording);
        r.NoteOn(60, 200, 100);
        r.NoteOff(60, 340);
        r.NoteOff(61, 400);
        var notes = r.Stop(1000);
        Assert.False(r.IsRecording);
        var n = Assert.Single(notes);
        Assert.Equal((100L, 240L, 60, 127), (n.StartTick, n.LengthTicks, n.Note, n.Velocity));
    }

    [Fact]
    public void カウントイン中は0から_長さは最低1()
    {
        var r = new MidiRecorder();
        r.Start();
        r.NoteOn(60, 0, -500);
        r.NoteOff(60, -100);
        var n = Assert.Single(r.Stop(0));
        Assert.Equal(0, n.StartTick);
        Assert.Equal(1, n.LengthTicks);
        Assert.Equal(1, n.Velocity);
    }

    [Fact]
    public void 離さずに押し直すと前の音を終える_止めると押したままの音も終える()
    {
        var r = new MidiRecorder();
        r.Start();
        r.NoteOn(60, 100, 0);
        r.NoteOn(60, 90, 100);
        r.NoteOn(64, 90, 150);
        var notes = r.Stop(300).OrderBy(n => n.StartTick).ToList();
        Assert.Equal(3, notes.Count);
        Assert.Equal(100, notes[0].LengthTicks);
        Assert.Equal(200, notes[1].LengthTicks);
        Assert.Equal(150, notes[2].LengthTicks);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(128)]
    public void 範囲外のノートは無視(int note)
    {
        var r = new MidiRecorder();
        r.Start();
        r.NoteOn(note, 100, 0);
        Assert.Empty(r.Stop(10));
    }

    [Fact]
    public void 録音を始め直すと前の内容は消える()
    {
        var r = new MidiRecorder();
        r.Start();
        r.NoteOn(60, 100, 0);
        r.Start();
        Assert.Empty(r.Stop(10));
    }

    [Theory]
    [InlineData("A", 0)]
    [InlineData("W", 1)]
    [InlineData("J", 11)]
    [InlineData("K", 12)]
    [InlineData("P", 15)]
    public void PCキーボード_割り当て(string key, int offset)
    {
        Assert.Equal(offset, PcKeyboardMap.GetOffset(key));
    }

    [Theory]
    [InlineData("Q")]
    [InlineData("a")]
    [InlineData("Space")]
    public void PCキーボード_割り当てなし(string key)
    {
        Assert.Null(PcKeyboardMap.GetOffset(key));
    }
}
