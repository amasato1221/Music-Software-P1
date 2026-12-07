using MusicSoftware.Core.Modes;
using MusicSoftware.Synth.Input;

namespace MusicSoftware.Synth.Tests.Input;

/// <summary>PcKeyboardMapper（PC キーボードの割り当て）のテスト。</summary>
public class PcKeyboardMapperTests
{
    private static KeyInput Down(string key, bool repeat = false, bool ctrl = false, bool alt = false) =>
        new(key, true, repeat, ctrl, false, alt);

    private static KeyInput Up(string key) => new(key, false, false, false, false, false);

    [Theory]
    [InlineData("A", 60)]
    [InlineData("W", 61)]
    [InlineData("S", 62)]
    [InlineData("E", 63)]
    [InlineData("D", 64)]
    [InlineData("F", 65)]
    [InlineData("T", 66)]
    [InlineData("G", 67)]
    [InlineData("Y", 68)]
    [InlineData("H", 69)]
    [InlineData("U", 70)]
    [InlineData("J", 71)]
    [InlineData("K", 72)]
    [InlineData("O", 73)]
    [InlineData("L", 74)]
    [InlineData("P", 75)]
    public void 割り当て_オクターブ4(string key, int note)
    {
        var m = new PcKeyboardMapper();
        Assert.Equal(new KeyAction(KeyActionType.NoteOn, note), m.Handle(Down(key)));
        Assert.Equal(new KeyAction(KeyActionType.NoteOff, note), m.Handle(Up(key)));
    }

    // 条件 key.Ctrl || key.Alt || !IsSynthKey（MCC はテスト仕様書の表 M-1）
    [Theory]
    [InlineData(true, true, "A", KeyActionType.NotHandled)]
    [InlineData(true, false, "A", KeyActionType.NotHandled)]
    [InlineData(false, true, "A", KeyActionType.NotHandled)]
    [InlineData(false, false, "Q", KeyActionType.NotHandled)]
    [InlineData(false, false, "A", KeyActionType.NoteOn)]
    [InlineData(true, true, "Q", KeyActionType.NotHandled)]
    [InlineData(true, false, "Q", KeyActionType.NotHandled)]
    [InlineData(false, true, "Q", KeyActionType.NotHandled)]
    public void 修飾キーとシンセ以外のキーはシェルへ回す(bool ctrl, bool alt, string key, KeyActionType expected)
    {
        var m = new PcKeyboardMapper();
        Assert.Equal(expected, m.Handle(Down(key, ctrl: ctrl, alt: alt)).Type);
    }

    // 条件 key.IsRepeat || _down.ContainsKey（MCC はテスト仕様書の表 M-2）
    [Fact]
    public void キーリピートと押しっぱなしは無視する()
    {
        var m = new PcKeyboardMapper();
        Assert.Equal(KeyActionType.Consumed, m.Handle(Down("A", repeat: true)).Type);   // 真・偽
        Assert.Equal(KeyActionType.NoteOn, m.Handle(Down("A")).Type);                   // 偽・偽
        Assert.Equal(KeyActionType.Consumed, m.Handle(Down("A")).Type);                 // 偽・真
        Assert.Equal(KeyActionType.Consumed, m.Handle(Down("A", repeat: true)).Type);   // 真・真
        Assert.Equal(1, m.PressedCount);
    }

    [Fact]
    public void 押していないキーを離しても何もしない()
    {
        var m = new PcKeyboardMapper();
        Assert.Equal(KeyActionType.Consumed, m.Handle(Up("A")).Type);
    }

    [Fact]
    public void オクターブ_ZとXで上下_範囲の端では変わらない()
    {
        var m = new PcKeyboardMapper();
        Assert.Equal(KeyActionType.OctaveChanged, m.Handle(Down("X")).Type);
        Assert.Equal(5, m.Octave);
        Assert.Equal(KeyActionType.OctaveChanged, m.Handle(Down("Z")).Type);
        Assert.Equal(4, m.Octave);
        Assert.Equal(KeyActionType.Consumed, m.Handle(Up("Z")).Type);
        Assert.Equal(KeyActionType.Consumed, m.Handle(Down("Z", repeat: true)).Type);
        Assert.Equal(KeyActionType.Consumed, m.Handle(new KeyInput("X", false, true, false, false, false)).Type);
        Assert.Equal(4, m.Octave);
        m.Octave = 1;
        Assert.Equal(KeyActionType.Consumed, m.Handle(Down("Z")).Type);
        m.Octave = 7;
        Assert.Equal(KeyActionType.Consumed, m.Handle(Down("X")).Type);
        m.Octave = 100;
        Assert.Equal(PcKeyboardMapper.MaxOctave, m.Octave);
        m.Octave = -1;
        Assert.Equal(PcKeyboardMapper.MinOctave, m.Octave);
    }

    [Fact]
    public void オクターブを変えた後に離しても押したときの音を止める()
    {
        var m = new PcKeyboardMapper();
        m.Handle(Down("A"));
        m.Handle(Down("X"));
        Assert.Equal(new KeyAction(KeyActionType.NoteOff, 60), m.Handle(Up("A")));
        Assert.Equal(new KeyAction(KeyActionType.NoteOn, 72), m.Handle(Down("A")));
    }

    [Fact]
    public void すべて離す()
    {
        var m = new PcKeyboardMapper();
        m.Handle(Down("A"));
        m.Handle(Down("D"));
        Assert.Equal(new[] { 60, 64 }, m.ReleaseAll().OrderBy(n => n));
        Assert.Equal(0, m.PressedCount);
        Assert.Empty(m.ReleaseAll());
    }

    [Fact]
    public void その他()
    {
        Assert.True(PcKeyboardMapper.IsSynthKey("Z"));
        Assert.True(PcKeyboardMapper.IsSynthKey("X"));
        Assert.False(PcKeyboardMapper.IsSynthKey("a"));
        Assert.Equal(24, PcKeyboardMapper.NoteOf(1, 0));
        Assert.Throws<ArgumentNullException>(() => new PcKeyboardMapper().Handle(null!));
    }
}
