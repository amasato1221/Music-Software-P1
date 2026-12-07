using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>Quantizer のテスト。</summary>
public class QuantizerTests
{
    [Fact]
    public void グリッド一覧_1の4から1の32と3連符()
    {
        Assert.Equal(new[] { 480, 240, 120, 60, 320, 160, 80, 40 }, Quantizer.Grids.Select(g => g.Ticks));
        Assert.Equal("1/16", Quantizer.Grids[Quantizer.DefaultGridIndex].Label);
        Assert.Equal("1/8 3連", Quantizer.Grids[5].ToString());
    }

    [Theory]
    [InlineData(59, 120, 0)]
    [InlineData(60, 120, 120)]
    [InlineData(179, 120, 120)]
    [InlineData(-61, 120, -120)]
    [InlineData(123, 0, 123)]
    [InlineData(123, -5, 123)]
    public void 四捨五入(long tick, int grid, long expected)
    {
        Assert.Equal(expected, Quantizer.Round(tick, grid));
    }

    [Theory]
    [InlineData(119, 120, 0)]
    [InlineData(120, 120, 120)]
    [InlineData(-1, 120, -120)]
    [InlineData(77, 0, 77)]
    public void 切り捨て(long tick, int grid, long expected)
    {
        Assert.Equal(expected, Quantizer.Floor(tick, grid));
    }

    [Theory]
    [InlineData(10, 120, 120)]
    [InlineData(170, 120, 120)]
    [InlineData(190, 120, 240)]
    [InlineData(0, 0, 1)]
    [InlineData(55, 0, 55)]
    public void 長さの丸め_最短は1マス(long length, int grid, long expected)
    {
        Assert.Equal(expected, Quantizer.QuantizeLength(length, grid));
    }

    [Fact]
    public void ノートの丸め_元は変えない_負の位置は0()
    {
        var n = new NoteEvent(-50, 100, 60, 90);
        NoteEvent q = Quantizer.Quantize(n, 120);
        Assert.Equal(0, q.StartTick);
        Assert.Equal(120, q.LengthTicks);
        Assert.Equal(60, q.Note);
        Assert.Equal(90, q.Velocity);
        Assert.Equal(-50, n.StartTick);
        Assert.Throws<ArgumentNullException>(() => Quantizer.Quantize(null!, 120));
    }
}
