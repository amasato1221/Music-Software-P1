using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Editing;

/// <summary>グリッドの値（表示名とティック数）。</summary>
/// <param name="Label">表示名（例 "1/16"、"1/8 3連"）</param>
/// <param name="Ticks">1マスのティック数</param>
public sealed record GridValue(string Label, int Ticks)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>グリッドへの丸め（開始位置・長さ）。</summary>
public static class Quantizer
{
    /// <summary>選べるグリッド（1/4～1/32、3連符）</summary>
    public static IReadOnlyList<GridValue> Grids { get; } = new[]
    {
        new GridValue("1/4", 480),
        new GridValue("1/8", 240),
        new GridValue("1/16", 120),
        new GridValue("1/32", 60),
        new GridValue("1/4 3連", 320),
        new GridValue("1/8 3連", 160),
        new GridValue("1/16 3連", 80),
        new GridValue("1/32 3連", 40),
    };

    /// <summary>既定のグリッド（1/16）の番号</summary>
    public const int DefaultGridIndex = 2;

    /// <summary>いちばん近いグリッドに丸める（ちょうど中間は後ろへ）。grid が 0 以下なら丸めない。</summary>
    public static long Round(long tick, int grid)
    {
        if (grid <= 0)
        {
            return tick;
        }

        return (long)Math.Floor(((double)tick / grid) + 0.5) * grid;
    }

    /// <summary>直前のグリッドに切り捨てる。grid が 0 以下なら丸めない。</summary>
    public static long Floor(long tick, int grid)
    {
        if (grid <= 0)
        {
            return tick;
        }

        return (long)Math.Floor((double)tick / grid) * grid;
    }

    /// <summary>長さをグリッドに丸める（最短は1マス）。</summary>
    public static long QuantizeLength(long length, int grid)
    {
        if (grid <= 0)
        {
            return Math.Max(1, length);
        }

        return Math.Max(grid, Round(length, grid));
    }

    /// <summary>ノートの開始位置と長さをグリッドに合わせた値を返す（元のノートは変えない）。</summary>
    public static NoteEvent Quantize(NoteEvent note, int grid)
    {
        ArgumentNullException.ThrowIfNull(note);
        return new NoteEvent(Math.Max(0, Round(note.StartTick, grid)), QuantizeLength(note.LengthTicks, grid), note.Note, note.Velocity);
    }
}
