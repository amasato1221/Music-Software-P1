namespace MusicSoftware.Sequencer.Model;

/// <summary>
/// 音声クリップ1つの、ファイルの秒とティックの換算（Issue #166）。
/// 曲のテンポに合わせないクリップは曲のテンポ（変化点を含む）で、合わせるクリップは元のテンポで一定に換算する
/// （合わせるクリップは拍で長さが決まり、曲のテンポを変えても同じ小節・拍に収まる）。
/// </summary>
public readonly struct ClipClock
{
    private readonly TempoMap? _map;
    private readonly double _ticksPerSecond;

    private ClipClock(TempoMap? map, double ticksPerSecond)
    {
        _map = map;
        _ticksPerSecond = ticksPerSecond;
    }

    /// <summary>クリップの換算を作る。</summary>
    /// <param name="clip">クリップ</param>
    /// <param name="map">曲のテンポの換算</param>
    public static ClipClock For(AudioClipRegion clip, TempoMap map)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(map);
        return clip.IsTempoSynced
            ? new ClipClock(null, clip.SourceTempo!.Value / 60.0 * SequencerProject.Ppq)
            : new ClipClock(map, 0);
    }

    /// <summary>曲のテンポに合わせて伸び縮みするか</summary>
    public bool IsTempoSynced => _map is null;

    /// <summary>位置からファイルの秒数だけ進んだ位置（ティック）。</summary>
    public double TickAfter(double fromTick, double seconds) =>
        _map is { } map ? map.TickAfter(fromTick, seconds) : fromTick + (seconds * _ticksPerSecond);

    /// <summary>2 つの位置の間のファイルの秒数。</summary>
    public double SecondsBetween(double fromTick, double toTick) =>
        _map is { } map ? map.SecondsBetween(fromTick, toTick) : (toTick - fromTick) / _ticksPerSecond;
}
