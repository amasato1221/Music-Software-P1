namespace MusicSoftware.Player.Models;

/// <summary>時間の表示形式。</summary>
public static class TimeFormat
{
    /// <summary>「分:秒」、1時間以上なら「時:分:秒」にする。負の値は 0 とみなす。</summary>
    public static string Format(TimeSpan time)
    {
        if (time < TimeSpan.Zero)
        {
            time = TimeSpan.Zero;
        }

        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes}:{time.Seconds:00}";
    }
}
