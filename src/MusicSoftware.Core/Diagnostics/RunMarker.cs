namespace MusicSoftware.Core.Diagnostics;

/// <summary>
/// 「実行中の印」の中身。起動時にアプリのデータフォルダへ書き、正常終了で消す（Issue #105）。
/// 次の起動で、もう動いていないプロセスの印が残っていれば「前回は異常終了した」とみなす。
/// </summary>
public sealed record RunMarker
{
    /// <summary>プロセス番号</summary>
    public int ProcessId { get; init; }

    /// <summary>プロセスの開始時刻（UTC）。番号の使い回しと区別するために使う</summary>
    public DateTime ProcessStartUtc { get; init; }

    /// <summary>アプリの版（読めなかった印では null）</summary>
    public string? Version { get; init; }

    /// <summary>起動した時刻（ログと同じ、その PC の時計の時刻。読めなかった印では null）</summary>
    public DateTime? StartedLocal { get; init; }

    /// <summary>最後に更新した時刻（その PC の時計の時刻。読めなかった印では null）</summary>
    public DateTime? UpdatedLocal { get; init; }

    /// <summary>最後に開いていたモードの ID（まだ決まっていなければ null）</summary>
    public string? LastModeId { get; init; }

    /// <summary>印のファイルが読めたか（壊れていたら false。そのときは時刻などが分からない）</summary>
    public bool Readable { get; init; } = true;

    /// <summary>壊れていて中身が読めなかった印</summary>
    public static RunMarker Unreadable { get; } = new() { Readable = false };
}
