using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Automation;

/// <summary>記録した動き1つ分（レーンの startTick～endTick を points で置き換える）。</summary>
/// <param name="Track">トラック</param>
/// <param name="ParameterId">パラメーターの ID</param>
/// <param name="StartTick">置き換える範囲の始め</param>
/// <param name="EndTick">置き換える範囲の終わり</param>
/// <param name="Points">記録した点（間引き済み）</param>
public sealed record AutomationTake(SequencerTrack Track, string ParameterId, long StartTick, long EndTick, IReadOnlyList<AutomationPoint> Points);

/// <summary>
/// 再生中のつまみの動きを記録する（ラッチ方式）。
/// つまみを動かした時点から再生を止めるまでを記録の範囲とし、最後に動かした値を止めるまで保つ。
/// ループで位置が戻ったら、そこで1回分を区切って新しく記録を始める。UI スレッドから使う。
/// </summary>
public sealed class AutomationRecorder
{
    /// <summary>記録した点を間引くときの値の許容差</summary>
    public const double ThinTolerance = 0.002;

    private readonly Dictionary<(SequencerTrack Track, string Id), List<AutomationPoint>> _current = new();
    private readonly List<AutomationTake> _done = new();

    /// <summary>記録中か</summary>
    public bool IsRecording { get; private set; }

    /// <summary>記録を始める（前の記録は捨てる）。</summary>
    public void Start()
    {
        _current.Clear();
        _done.Clear();
        IsRecording = true;
    }

    /// <summary>このパラメーターを記録中か（記録中は再生にレーンではなくつまみの値を使う）。</summary>
    public bool IsTouched(SequencerTrack track, string parameterId) =>
        IsRecording && _current.ContainsKey((track, parameterId));

    /// <summary>つまみの値を記録する。記録中でなければ何もしない。</summary>
    /// <returns>記録したら true</returns>
    public bool Write(SequencerTrack track, string parameterId, long tick, double value)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(parameterId);
        if (!IsRecording)
        {
            return false;
        }

        var key = (track, parameterId);
        var point = new AutomationPoint(Math.Max(0, tick), AutomationCurve.ClampValue(value));
        if (!_current.TryGetValue(key, out List<AutomationPoint>? points))
        {
            _current[key] = new List<AutomationPoint> { point };
            return true;
        }

        AutomationPoint last = points[^1];
        if (point.Tick < last.Tick)
        {
            // ループで戻った：ここまでを1回分にして、新しく始める
            _done.Add(MakeTake(track, parameterId, points, last.Tick));
            _current[key] = new List<AutomationPoint> { point };
        }
        else if (point.Tick == last.Tick)
        {
            // 同じ位置なら最後の値だけ残す
            points[^1] = point;
        }
        else
        {
            points.Add(point);
        }

        return true;
    }

    /// <summary>記録を終え、記録した動きを返す。最後に動かした値は stopTick まで保つ。</summary>
    public IReadOnlyList<AutomationTake> Stop(long stopTick)
    {
        if (!IsRecording)
        {
            return Array.Empty<AutomationTake>();
        }

        foreach (KeyValuePair<(SequencerTrack Track, string Id), List<AutomationPoint>> pair in _current)
        {
            long end = Math.Max(stopTick, pair.Value[^1].Tick);
            _done.Add(MakeTake(pair.Key.Track, pair.Key.Id, pair.Value, end));
        }

        var result = _done.ToList();
        _current.Clear();
        _done.Clear();
        IsRecording = false;
        return result;
    }

    private static AutomationTake MakeTake(SequencerTrack track, string id, List<AutomationPoint> points, long endTick)
    {
        var all = points.ToList();
        if (endTick > all[^1].Tick)
        {
            // 最後の値を範囲の終わりまで保つ
            all.Add(new AutomationPoint(endTick, all[^1].Value));
        }

        return new AutomationTake(track, id, all[0].Tick, endTick, AutomationCurve.Thin(all, ThinTolerance));
    }
}
