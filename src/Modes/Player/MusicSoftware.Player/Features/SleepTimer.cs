namespace MusicSoftware.Player.Features;

/// <summary>スリープタイマーの1回分の判定結果。</summary>
/// <param name="VolumeFactor">音量の倍率（1=そのまま、フェード中は 1→0）</param>
/// <param name="Expired">時間になり、フェードも終わった（停止する）</param>
public readonly record struct SleepTimerTick(float VolumeFactor, bool Expired);

/// <summary>
/// スリープタイマー。指定した時間がたったら5秒かけて音量を下げ、その後に停止を知らせる。
/// </summary>
public sealed class SleepTimer
{
    /// <summary>音量を下げる時間</summary>
    public static readonly TimeSpan FadeDuration = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _time;
    private DateTimeOffset _end;

    /// <summary>作成する。</summary>
    public SleepTimer(TimeProvider time)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>選べる時間（分）</summary>
    public static IReadOnlyList<int> Choices { get; } = [15, 30, 45, 60, 90];

    /// <summary>動いているか</summary>
    public bool IsRunning { get; private set; }

    /// <summary>停止までの残り時間（動いていなければ 0）</summary>
    public TimeSpan Remaining
    {
        get
        {
            if (!IsRunning)
            {
                return TimeSpan.Zero;
            }

            TimeSpan left = _end - _time.GetUtcNow();
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>開始する（動いていれば時間を設定し直す）。</summary>
    /// <param name="minutes">15/30/45/60/90 のいずれか</param>
    public void Start(int minutes)
    {
        if (!Choices.Contains(minutes))
        {
            throw new ArgumentOutOfRangeException(nameof(minutes), "15/30/45/60/90 分のいずれかを指定してください。");
        }

        _end = _time.GetUtcNow().AddMinutes(minutes);
        IsRunning = true;
    }

    /// <summary>取り消す。</summary>
    public void Cancel() => IsRunning = false;

    /// <summary>時間を確認する（画面の定期処理から呼ぶ）。</summary>
    public SleepTimerTick Update()
    {
        if (!IsRunning)
        {
            return new SleepTimerTick(1f, false);
        }

        TimeSpan over = _time.GetUtcNow() - _end;
        if (over < TimeSpan.Zero)
        {
            return new SleepTimerTick(1f, false);
        }

        if (over >= FadeDuration)
        {
            IsRunning = false;
            return new SleepTimerTick(0f, true);
        }

        return new SleepTimerTick((float)(1 - over / FadeDuration), false);
    }
}
