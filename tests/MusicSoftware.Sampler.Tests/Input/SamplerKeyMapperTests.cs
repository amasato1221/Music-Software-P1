using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Input;

namespace MusicSoftware.Sampler.Tests.Input;

/// <summary>SamplerKeyMapper（PC キーボードの割り当て）のテスト。複合条件は仕様書 3.4 を参照。</summary>
public class SamplerKeyMapperTests
{
    private static KeyInput Down(string key, bool repeat = false, bool ctrl = false, bool alt = false) => new(key, true, repeat, ctrl, false, alt);

    private static KeyInput Up(string key) => new(key, false, false, false, false, false);

    [Theory]
    [InlineData("D1", 36)]
    [InlineData("R", 43)]
    [InlineData("A", 44)]
    [InlineData("Z", 48)]
    [InlineData("V", 51)]
    public void パッドのキーはパッドのノート(string key, int note)
    {
        var m = new SamplerKeyMapper();
        Assert.Equal(new SamplerKeyAction(SamplerKeyActionType.NoteOn, note), m.Handle(Down(key)));
        Assert.Equal(new SamplerKeyAction(SamplerKeyActionType.NoteOff, note), m.Handle(Up(key)));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void CtrlかAlt付きは扱わない(bool ctrl, bool alt)
    {
        var m = new SamplerKeyMapper();
        Assert.Equal(SamplerKeyActionType.NotHandled, m.Handle(Down("D1", ctrl: ctrl, alt: alt)).Type);
    }

    [Fact]
    public void 割り当てのないキーは扱わない_押すときも離すときも()
    {
        var m = new SamplerKeyMapper();
        Assert.Equal(SamplerKeyActionType.NotHandled, m.Handle(Down("P")).Type);
        Assert.Equal(SamplerKeyActionType.NotHandled, m.Handle(Up("P")).Type);
    }

    [Fact]
    public void 押していないキーを離しても音は止めない_割り当てのキーなら消費()
    {
        var m = new SamplerKeyMapper();
        Assert.Equal(SamplerKeyActionType.Consumed, m.Handle(Up("Q")).Type);
    }

    [Fact]
    public void キーリピートと押しっぱなしは消費だけ()
    {
        var m = new SamplerKeyMapper();
        m.Handle(Down("Q"));
        Assert.Equal(SamplerKeyActionType.Consumed, m.Handle(Down("Q", repeat: true)).Type);
        Assert.Equal(SamplerKeyActionType.Consumed, m.Handle(Down("Q")).Type);
    }

    [Fact]
    public void 鍵盤ではAがC_オクターブで変わる()
    {
        var m = new SamplerKeyMapper { Style = SamplerPlayStyle.Keyboard };
        Assert.Equal(60, m.Handle(Down("A")).Note);
        Assert.Equal(75, m.Handle(Down("P")).Note);
        Assert.Equal(SamplerKeyActionType.OctaveChanged, m.Handle(Down("X")).Type);
        Assert.Equal(5, m.Octave);
        Assert.Equal(SamplerKeyActionType.OctaveChanged, m.Handle(Down("Z")).Type);
        Assert.Equal(4, m.Octave);
        Assert.Equal(SamplerKeyActionType.NotHandled, m.Handle(Down("D1")).Type);
    }

    [Fact]
    public void オクターブは端で止まる()
    {
        var m = new SamplerKeyMapper { Style = SamplerPlayStyle.Keyboard, Octave = 99 };
        Assert.Equal(SamplerKeyMapper.MaxOctave, m.Octave);
        Assert.Equal(SamplerKeyActionType.Consumed, m.Handle(Down("X")).Type);
        m.Handle(Up("X"));
        m.Octave = -5;
        Assert.Equal(SamplerKeyActionType.Consumed, m.Handle(Down("Z")).Type);
    }

    [Fact]
    public void 途中で鳴らし方を変えても押したときの音を止める()
    {
        var m = new SamplerKeyMapper();
        m.Handle(Down("A"));   // パッド 9
        m.Style = SamplerPlayStyle.Keyboard;
        Assert.Equal(new SamplerKeyAction(SamplerKeyActionType.NoteOff, 44), m.Handle(Up("A")));
    }

    [Fact]
    public void すべて離す()
    {
        var m = new SamplerKeyMapper();
        m.Handle(Down("D1"));
        m.Handle(Down("D2"));
        Assert.Equal(new[] { 36, 37 }, m.ReleaseAll().OrderBy(n => n));
        Assert.Empty(m.ReleaseAll());
    }

    [Fact]
    public void キーの表示名とnullの入力()
    {
        Assert.Equal("1", SamplerKeyMapper.PadKeyLabel(0));
        Assert.Equal("Q", SamplerKeyMapper.PadKeyLabel(4));
        Assert.Equal("D", SamplerKeyMapper.PadKeyLabel(10));
        Assert.Throws<ArgumentNullException>(() => new SamplerKeyMapper().Handle(null!));
    }
}
