using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Arrangement;

/// <summary>
/// 小節とティックの換算（アレンジ画面のルーラー・帯の区切りで使う）。小節の番号は 0 始まり（画面には +1 して出す）。
/// 今は曲全体で拍子が 1 つなので小節は等間隔。テンポ・拍子の変化（Issue #164）を入れるときは、
/// 小節の位置の計算をこのクラスにまとめてあるので、ここを変化点に合わせて直せば呼び出し側は変えずに済む。
/// </summary>
public sealed class BarTimeline
{
    /// <summary>1 小節のティック数を指定して作る。</summary>
    /// <param name="ticksPerBar">1 小節のティック数（1 以上）</param>
    public BarTimeline(long ticksPerBar)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ticksPerBar, 1);
        TicksPerBar = ticksPerBar;
    }

    /// <summary>1 小節のティック数</summary>
    public long TicksPerBar { get; }

    /// <summary>曲の拍子から作る。</summary>
    public static BarTimeline For(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new BarTimeline(project.TicksPerBar);
    }

    /// <summary>ティックを含む小節の番号（0 始まり。0 より前は 0）。</summary>
    public long BarIndexAt(long tick) => tick <= 0 ? 0 : tick / TicksPerBar;

    /// <summary>小節の頭のティック（番号が負なら 0）。</summary>
    public long BarStart(long barIndex) => Math.Max(0, barIndex) * TicksPerBar;

    /// <summary>ティックを、それを含む小節の頭へ切り下げる。</summary>
    public long FloorToBar(long tick) => BarStart(BarIndexAt(tick));

    /// <summary>ティックを、次の小節の頭へ切り上げる（小節の頭ちょうどならそのまま。0 以下は 0）。</summary>
    public long CeilingToBar(long tick)
    {
        long floor = FloorToBar(tick);
        return tick <= floor ? floor : floor + TicksPerBar;
    }

    /// <summary>
    /// 範囲に頭がある小節を、<paramref name="every"/> 小節おきに返す（番号が every の倍数の小節だけ。ルーラーの番号を間引くため）。
    /// </summary>
    /// <param name="fromTick">範囲の始め（これより前の小節は含めない。切り下げた小節から数える）</param>
    /// <param name="toTick">範囲の終わり（この位置に頭がある小節まで含める）</param>
    /// <param name="every">何小節おきか（1 未満は 1）</param>
    public IEnumerable<(long Index, long Tick)> BarsBetween(long fromTick, long toTick, long every = 1)
    {
        long step = Math.Max(1, every);
        long first = BarIndexAt(fromTick);
        first -= first % step;
        for (long index = first; BarStart(index) <= toTick; index += step)
        {
            yield return (index, BarStart(index));
        }
    }
}
