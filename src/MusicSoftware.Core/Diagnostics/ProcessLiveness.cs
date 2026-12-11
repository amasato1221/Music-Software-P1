using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace MusicSoftware.Core.Diagnostics;

/// <summary>プロセスがまだ動いているかを調べる（実行中の印が、同時に開いている別のアプリのものかを見分けるため）。</summary>
public static class ProcessLiveness
{
    /// <summary>開始時刻のずれをこの秒数まで同じとみなす（OS が返す時刻の丸め）</summary>
    public const double StartToleranceSeconds = 2;

    /// <summary>このプロセスの開始時刻（UTC）。取れなければ今の時刻。</summary>
    public static DateTime CurrentStartUtc() => StartOrNow(ReadCurrentStartUtc(), DateTime.UtcNow);

    /// <summary>開始時刻が取れていればそれ、取れなければ今の時刻を返す。</summary>
    internal static DateTime StartOrNow(DateTime? startUtc, DateTime nowUtc) => startUtc ?? nowUtc;

    /// <summary>
    /// その番号のプロセスが動いていて、開始時刻も同じか。番号は使い回されるので開始時刻まで見る。
    /// 調べられない（権限がないなど）ときは、誤って異常終了と知らせないよう「動いている」とみなす。
    /// </summary>
    public static bool IsAlive(int processId, DateTime startUtc)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            return false;   // その番号のプロセスはない
        }

        using (process)
        {
            return Matches(ReadStartUtcOrUnknown(process, out bool unknown), unknown, startUtc);
        }
    }

    /// <summary>
    /// 動いているプロセスの開始時刻と、印の開始時刻を比べる。
    /// </summary>
    /// <param name="actualStartUtc">プロセスの開始時刻（終わっていたら null）</param>
    /// <param name="unknown">開始時刻を調べられなかったか（権限がないなど）</param>
    /// <param name="expectedStartUtc">印に書いた開始時刻</param>
    /// <returns>同じプロセスが動いているとみなすなら true</returns>
    public static bool Matches(DateTime? actualStartUtc, bool unknown, DateTime expectedStartUtc)
    {
        if (unknown)
        {
            return true;
        }

        return actualStartUtc is { } actual && Math.Abs((actual - expectedStartUtc).TotalSeconds) <= StartToleranceSeconds;
    }

    [ExcludeFromCodeCoverage(Justification = "OS のプロセス情報を読むだけ。権限がない・終了済みの扱いは Matches のテストで確かめる")]
    private static DateTime? ReadStartUtcOrUnknown(Process process, out bool unknown)
    {
        unknown = false;
        try
        {
            return process.HasExited ? null : process.StartTime.ToUniversalTime();
        }
        catch (InvalidOperationException)
        {
            return null;    // 調べている間に終わった
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or NotSupportedException or UnauthorizedAccessException)
        {
            unknown = true;
            return null;
        }
    }

    [ExcludeFromCodeCoverage(Justification = "OS のプロセス情報を読むだけ")]
    private static DateTime? ReadCurrentStartUtc()
    {
        using Process self = Process.GetCurrentProcess();
        DateTime? start = ReadStartUtcOrUnknown(self, out bool unknown);
        return unknown ? null : start;
    }
}
