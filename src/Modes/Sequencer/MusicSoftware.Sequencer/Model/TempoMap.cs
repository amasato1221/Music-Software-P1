namespace MusicSoftware.Sequencer.Model;

/// <summary>
/// テンポの変化点からティックと秒を換算する（Issue #164）。作った後は変わらないので、音声スレッドからそのまま読める。
/// 0 より前（カウントイン中）は最初のテンポで延ばして数える。
/// </summary>
public sealed class TempoMap
{
    private readonly long[] _ticks;
    private readonly double[] _bpm;
    private readonly double[] _seconds;

    /// <summary>最初のテンポと変化点から作る。</summary>
    /// <param name="initialBpm">曲の最初のテンポ（範囲外は丸める）</param>
    /// <param name="changes">変化点（順不同でよい。位置が 0 以下の変化点は最初のテンポを置き換え、同じ位置は後のものを使う）</param>
    public TempoMap(double initialBpm, IEnumerable<TempoChange>? changes = null)
    {
        var points = new SortedDictionary<long, double> { [0] = SequencerProject.ClampTempo(initialBpm) };
        foreach (TempoChange change in changes ?? Array.Empty<TempoChange>())
        {
            points[Math.Max(0, change.Tick)] = SequencerProject.ClampTempo(change.Bpm);
        }

        _ticks = points.Keys.ToArray();
        _bpm = points.Values.ToArray();
        _seconds = new double[_ticks.Length];
        for (int i = 1; i < _ticks.Length; i++)
        {
            _seconds[i] = _seconds[i - 1] + SegmentSeconds(_ticks[i] - _ticks[i - 1], _bpm[i - 1]);
        }
    }

    /// <summary>プロジェクトのテンポと変化点から作る。</summary>
    public static TempoMap For(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new TempoMap(project.Tempo, project.TempoChanges);
    }

    /// <summary>曲の最初のテンポ</summary>
    public double InitialTempo => _bpm[0];

    /// <summary>途中で変わるか（変化点が 1 つ以上あるか）</summary>
    public bool HasChanges => _ticks.Length > 1;

    /// <summary>テンポが切り替わる位置とテンポ（最初の 0 を含む、位置の順）。</summary>
    public IEnumerable<(long Tick, double Bpm)> Points => _ticks.Select((t, i) => (t, _bpm[i]));

    /// <summary>その位置のテンポ。</summary>
    public double TempoAt(double tick) => _bpm[IndexAt(tick)];

    /// <summary>ティック（曲の頭から）→ 秒（曲の頭から）。</summary>
    public double SecondsAt(double tick)
    {
        int i = IndexAt(tick);
        return _seconds[i] + SegmentSeconds(tick - _ticks[i], _bpm[i]);
    }

    /// <summary>秒（曲の頭から）→ ティック（曲の頭から）。</summary>
    public double TickAt(double seconds)
    {
        int i = Array.BinarySearch(_seconds, seconds);
        i = i >= 0 ? i : Math.Max(0, ~i - 1);
        return _ticks[i] + ((seconds - _seconds[i]) * _bpm[i] / 60.0 * SequencerProject.Ppq);
    }

    /// <summary>2 つの位置の間の秒数（終わり−始め。逆順なら負）。</summary>
    public double SecondsBetween(double fromTick, double toTick) => SecondsAt(toTick) - SecondsAt(fromTick);

    /// <summary>位置から秒数だけ進んだ位置（ティック）。</summary>
    public double TickAfter(double fromTick, double seconds) => TickAt(SecondsAt(fromTick) + seconds);

    /// <summary>その位置より後の最初の変化点の位置（なければ <see cref="double.PositiveInfinity"/>）。</summary>
    public double NextChangeAfter(double tick)
    {
        int i = IndexAt(tick) + 1;
        return i < _ticks.Length ? _ticks[i] : double.PositiveInfinity;
    }

    /// <summary>1 秒あたりのティック数（その位置のテンポ）。</summary>
    public double TicksPerSecondAt(double tick) => TempoAt(tick) / 60.0 * SequencerProject.Ppq;

    private static double SegmentSeconds(double ticks, double bpm) => ticks / SequencerProject.Ppq * 60.0 / bpm;

    /// <summary>位置を含む区間の番号（0 より前は 0）。</summary>
    private int IndexAt(double tick)
    {
        int lo = 0;
        int hi = _ticks.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_ticks[mid] <= tick)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }
}
