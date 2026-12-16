namespace MusicSoftware.Sequencer.Engine;

/// <summary>
/// タップテンポ（Issue #164）。ボタンを押した間隔の平均からテンポを決める。
/// <see cref="MinTaps"/> 回押すまではテンポを返さない。前に押してから <see cref="ResetAfter"/> 以上あいたら数え直す。
/// 平均は直近 <see cref="MaxTaps"/> 回分（途中でテンポを変えたとき、古い間隔に引きずられないように）。
/// </summary>
public sealed class TapTempo
{
    /// <summary>テンポを決めるのに要る回数</summary>
    public const int MinTaps = 4;

    /// <summary>平均に使う回数の上限</summary>
    public const int MaxTaps = 8;

    /// <summary>この時間あいたら数え直す</summary>
    public static readonly TimeSpan ResetAfter = TimeSpan.FromSeconds(2);

    private readonly List<TimeSpan> _taps = new();

    /// <summary>今までに数えた回数（数え直すと 1 から）</summary>
    public int Count => _taps.Count;

    /// <summary>
    /// 押した時刻を足す。<see cref="MinTaps"/> 回以上たまったら、間隔の平均から求めたテンポ（BPM、丸めない）を返す。それまでは null。
    /// </summary>
    /// <param name="now">押した時刻（増えていく時計の値）</param>
    public double? Tap(TimeSpan now)
    {
        if (_taps.Count > 0 && (now - _taps[^1] >= ResetAfter || now <= _taps[^1]))
        {
            _taps.Clear();
        }

        _taps.Add(now);
        if (_taps.Count > MaxTaps)
        {
            _taps.RemoveAt(0);
        }

        if (_taps.Count < MinTaps)
        {
            return null;
        }

        double average = (_taps[^1] - _taps[0]).TotalSeconds / (_taps.Count - 1);
        return 60.0 / average;
    }

    /// <summary>数え直す。</summary>
    public void Reset() => _taps.Clear();
}
