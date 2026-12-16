namespace MusicSoftware.Core.DataStorage;

/// <summary>録音中の空き容量の見張りの結果。</summary>
public enum RecordingSpaceSignal
{
    /// <summary>何もしなくてよい（調べる時間でない・足りている・分からない・もう知らせた）</summary>
    None,

    /// <summary>残りが少なくなった（1回だけ知らせる）</summary>
    Low,

    /// <summary>ほとんど残っていない。録音を止めて保存する（1回だけ）</summary>
    Critical,
}

/// <summary>
/// 録音中に空き容量を見張る（詳細設計書 2.29）。画面のタイマーなどから録音した長さを渡して呼ぶ。
/// ドライブを調べるのは <see cref="Interval"/> ごと（録音した長さで数えるので、一時停止中は調べない）。
/// </summary>
public sealed class RecordingSpaceMonitor
{
    /// <summary>調べる間隔（録音した長さで 5 秒ごと）</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>ここまで減ったら録音を止めて保存する（100 MB。ファイルを閉じる分と OS の分を残す）。</summary>
    public const long CriticalBytes = 100 * FreeSpaceCheck.MB;

    /// <summary>止めるまでの残りがこの長さ（5 分）を切ったら知らせる。</summary>
    public const double LowSeconds = 300;

    private readonly IFreeSpaceProbe _probe;
    private readonly string _folder;
    private readonly long _bytesPerSecond;
    private TimeSpan? _lastCheck;
    private bool _warned;
    private bool _stopped;

    /// <summary>作る。</summary>
    /// <param name="probe">空き容量の調べ方</param>
    /// <param name="folder">録音の保存先（フォルダかファイル）</param>
    /// <param name="bytesPerSecond">1 秒の録音で増えるバイト数</param>
    public RecordingSpaceMonitor(IFreeSpaceProbe probe, string folder, long bytesPerSecond)
    {
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytesPerSecond);
        _folder = folder;
        _bytesPerSecond = bytesPerSecond;
    }

    /// <summary>知らせる残りの量（止める量＋5 分の録音分）</summary>
    public long LowBytes
    {
        get
        {
            // 速さがとても大きくてもあふれないよう、double で計算して上限に丸める
            double low = CriticalBytes + (_bytesPerSecond * LowSeconds);
            return low >= long.MaxValue ? long.MaxValue : (long)low;
        }
    }

    /// <summary>最後に調べた空き容量（調べていない・分からなければ null）</summary>
    public long? LastFree { get; private set; }

    /// <summary>止めるまでに録れる残りの長さ（最後に調べた空き容量から。分からなければ null）</summary>
    public TimeSpan? Remaining => LastFree is long free
        ? TimeSpan.FromSeconds(Math.Max(0, free - CriticalBytes) / (double)_bytesPerSecond)
        : null;

    /// <summary>
    /// 録音した長さを渡して確かめる。最初の呼び出しと、前に調べてから <see cref="Interval"/> 以上録音したときだけドライブを調べる。
    /// </summary>
    /// <param name="elapsed">これまでに録音した長さ</param>
    public RecordingSpaceSignal Check(TimeSpan elapsed)
    {
        if (_stopped || (_lastCheck is TimeSpan last && elapsed - last < Interval))
        {
            return RecordingSpaceSignal.None;
        }

        _lastCheck = elapsed;
        LastFree = _probe.FreeBytes(_folder);
        if (LastFree is not long free)
        {
            return RecordingSpaceSignal.None;
        }

        if (free <= CriticalBytes)
        {
            _stopped = true;
            return RecordingSpaceSignal.Critical;
        }

        if (free <= LowBytes && !_warned)
        {
            _warned = true;
            return RecordingSpaceSignal.Low;
        }

        return RecordingSpaceSignal.None;
    }

    /// <summary>残りが少ないときにステータスバーへ出す文。</summary>
    public string LowMessage(string what)
    {
        int minutes = Remaining is TimeSpan r ? Math.Max(1, (int)Math.Floor(r.TotalMinutes)) : 0;
        return $"保存先の空き容量が少なくなりました（{what}はあと約 {minutes} 分で止まります）。要らないファイルを消すか、早めに止めてください。";
    }

    /// <summary>止めたときに出す文。</summary>
    public static string CriticalMessage(string what) =>
        $"保存先のドライブの空き容量がほとんどなくなったため、{what}を止めて、そこまでを保存しました。\n"
        + "「設定 → データと容量…」で要らないファイルを消してから、続きを録音してください。";
}
