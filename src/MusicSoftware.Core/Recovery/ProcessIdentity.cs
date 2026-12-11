using System.Diagnostics;

namespace MusicSoftware.Core.Recovery;

/// <summary>
/// 自動保存を書いたアプリ（プロセス）を見分ける印。プロセス番号は使い回されるため、開始時刻と組で比べる。
/// </summary>
/// <param name="ProcessId">プロセス番号</param>
/// <param name="StartedUtc">プロセスの開始時刻（UTC）</param>
public sealed record ProcessIdentity(int ProcessId, DateTime StartedUtc)
{
    /// <summary>開始時刻の比較で許す誤差（OS によって細かい桁が丸められるため）</summary>
    internal static readonly TimeSpan StartTolerance = TimeSpan.FromSeconds(2);

    /// <summary>今動いているこのアプリ</summary>
    public static ProcessIdentity Current { get; } = FromProcess(Process.GetCurrentProcess());

    /// <summary>
    /// その印のアプリがまだ動いているか。同じ番号のプロセスがあり、開始時刻もほぼ同じなら動いているとみなす。
    /// </summary>
    public static bool IsAlive(ProcessIdentity owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        try
        {
            using Process process = Process.GetProcessById(owner.ProcessId);
            return IsSameStart(process.StartTime.ToUniversalTime(), owner.StartedUtc);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // その番号のプロセスがない（終了済み）、または開始時刻を読めない（別ユーザーのプロセスなど）
            return false;
        }
    }

    /// <summary>2つの開始時刻が同じとみなせるか</summary>
    internal static bool IsSameStart(DateTime a, DateTime b) => (a - b).Duration() <= StartTolerance;

    private static ProcessIdentity FromProcess(Process process)
    {
        using (process)
        {
            return new ProcessIdentity(process.Id, process.StartTime.ToUniversalTime());
        }
    }
}
