using MusicSoftware.Core.Diagnostics;

namespace MusicSoftware.Core.Recovery;

/// <summary>
/// 自動保存を書いたアプリ（プロセス）を見分ける印。プロセス番号は使い回されるため、開始時刻と組で比べる
/// （まだ動いているかは <see cref="ProcessLiveness.IsAlive"/> で調べる。異常終了の検知と同じ決まり）。
/// </summary>
/// <param name="ProcessId">プロセス番号</param>
/// <param name="StartedUtc">プロセスの開始時刻（UTC）</param>
public sealed record ProcessIdentity(int ProcessId, DateTime StartedUtc)
{
    /// <summary>今動いているこのアプリ</summary>
    public static ProcessIdentity Current { get; } = new(Environment.ProcessId, ProcessLiveness.CurrentStartUtc());

    /// <summary>その印のアプリがまだ動いているか（調べられないときは動いているとみなす）</summary>
    public static bool IsAlive(ProcessIdentity owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return ProcessLiveness.IsAlive(owner.ProcessId, owner.StartedUtc);
    }
}
