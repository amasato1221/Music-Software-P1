using System.Diagnostics;
using System.Text.Json;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.Util;

namespace MusicSoftware.Core.Tests;

/// <summary>前回の異常終了の検知（Issue #105）のテストで使う道具。</summary>
internal static class AbnormalExitFixtures
{
    public static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    public static string NewFolder() => Path.Combine(Path.GetTempPath(), "msrun_" + Guid.NewGuid());

    /// <summary>前回の起動の印をファイルに書いておく。</summary>
    public static string WriteMarker(string folder, RunMarker marker)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, RunMarkerStore.FilePrefix + marker.ProcessId + RunMarkerStore.FileExtension);
        File.WriteAllText(path, JsonSerializer.Serialize(marker));
        return path;
    }

    public static RunMarker Previous(int pid = 111, string? mode = "player") => new()
    {
        ProcessId = pid,
        ProcessStartUtc = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc),
        Version = "0.13.0",
        StartedLocal = new DateTime(2026, 12, 10, 9, 0, 0),
        UpdatedLocal = new DateTime(2026, 12, 10, 9, 30, 0),
        LastModeId = mode,
    };
}

/// <summary>送った報告を記録する窓口。</summary>
internal sealed class RecordingProblemReporter : IProblemReporter
{
    public List<ProblemReport> Reports { get; } = new();

    public void Report(ProblemReport report) => Reports.Add(report);
}

public class RunMarkerStoreTests
{
    private readonly RecordingLogger _logger = new();
    private readonly FakeTimeProvider _time = new(AbnormalExitFixtures.Now);

    private RunMarkerStore Create(string folder, Func<int, DateTime, bool>? isAlive = null) =>
        new(folder, _logger, _time, isAlive ?? ((_, _) => false));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void フォルダが空_例外(string folder)
    {
        Assert.Throws<ArgumentException>(() => new RunMarkerStore(folder, _logger));
    }

    [Fact]
    public void ログがnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new RunMarkerStore("x", null!));
    }

    [Fact]
    public void 既定の部品で作れる_印の場所はプロセス番号ごと()
    {
        var store = new RunMarkerStore("dir", _logger);
        Assert.Equal(Path.Combine("dir", "running-42.json"), store.PathFor(42));
        Assert.Null(store.Current);
    }

    [Fact]
    public void 初めての起動_フォルダを作って自分の印を書き_異常終了はなし()
    {
        string folder = AbnormalExitFixtures.NewFolder();
        RunMarkerStore store = Create(folder);

        IReadOnlyList<RunMarker> abnormal = store.Begin(7, new DateTime(2026, 12, 11, 1, 0, 0, DateTimeKind.Utc), "0.14.0");

        Assert.Empty(abnormal);
        RunMarker written = JsonSerializer.Deserialize<RunMarker>(File.ReadAllText(store.PathFor(7)))!;
        Assert.Equal(7, written.ProcessId);
        Assert.Equal("0.14.0", written.Version);
        Assert.Equal(AbnormalExitFixtures.Now.DateTime, written.StartedLocal);
        Assert.Equal(AbnormalExitFixtures.Now.DateTime, written.UpdatedLocal);
        Assert.Null(written.LastModeId);
        Assert.True(written.Readable);
        Assert.Equal(written, store.Current);
        Assert.False(File.Exists(store.PathFor(7) + ".tmp"));
        Assert.DoesNotContain(_logger.Messages, m => m.StartsWith("WARN"));
    }

    [Fact]
    public void 動いていないプロセスの印_異常終了として返して消す()
    {
        string folder = AbnormalExitFixtures.NewFolder();
        RunMarker previous = AbnormalExitFixtures.Previous();
        string path = AbnormalExitFixtures.WriteMarker(folder, previous);
        var asked = new List<(int, DateTime)>();
        RunMarkerStore store = Create(folder, (pid, start) =>
        {
            asked.Add((pid, start));
            return false;
        });

        IReadOnlyList<RunMarker> abnormal = store.Begin(7, DateTime.UtcNow, "0.14.0");

        Assert.Equal(new[] { previous }, abnormal);
        Assert.Equal(new[] { (111, previous.ProcessStartUtc) }, asked);
        Assert.False(File.Exists(path));
        Assert.Contains("WARN 前回の起動が正常に終了していませんでした（1件）", _logger.Messages);
    }

    [Fact]
    public void 動いているプロセスの印_同時に開いている別のアプリなので触らない()
    {
        string folder = AbnormalExitFixtures.NewFolder();
        string path = AbnormalExitFixtures.WriteMarker(folder, AbnormalExitFixtures.Previous());
        RunMarkerStore store = Create(folder, (_, _) => true);

        Assert.Empty(store.Begin(7, DateTime.UtcNow, "0.14.0"));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void 壊れた印_読めない異常終了として返して消す()
    {
        string folder = AbnormalExitFixtures.NewFolder();
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "running-5.json");
        File.WriteAllText(path, "{ 壊れている");
        bool asked = false;
        RunMarkerStore store = Create(folder, (_, _) => asked = true);

        IReadOnlyList<RunMarker> abnormal = store.Begin(7, DateTime.UtcNow, "0.14.0");

        Assert.Same(RunMarker.Unreadable, Assert.Single(abnormal));
        Assert.False(abnormal[0].Readable);
        Assert.False(asked);   // 読めない印は動いているかを調べない
        Assert.False(File.Exists(path));
        Assert.Contains("WARN 実行中の印が壊れていました", _logger.Messages);
    }

    [Fact]
    public void 同じ番号の古い印_開始時刻が違えば異常終了で自分の印に置き換わる()
    {
        string folder = AbnormalExitFixtures.NewFolder();
        RunMarker previous = AbnormalExitFixtures.Previous(pid: 7);
        AbnormalExitFixtures.WriteMarker(folder, previous);
        DateTime myStart = new(2026, 12, 11, 1, 0, 0, DateTimeKind.Utc);
        RunMarkerStore store = Create(folder, (_, start) => start == myStart);

        IReadOnlyList<RunMarker> abnormal = store.Begin(7, myStart, "0.14.0");

        Assert.Equal(previous, Assert.Single(abnormal));
        Assert.Equal(myStart, JsonSerializer.Deserialize<RunMarker>(File.ReadAllText(store.PathFor(7)))!.ProcessStartUtc);
    }

    [Fact]
    public void 印以外のファイルは見ない()
    {
        string folder = AbnormalExitFixtures.NewFolder();
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "other.json"), "x");
        File.WriteAllText(Path.Combine(folder, "running-3.txt"), "x");

        Assert.Empty(Create(folder).Begin(7, DateTime.UtcNow, "0.14.0"));
    }

    [Fact]
    public void モードの変更_印に書き残し_同じモードなら書かない()
    {
        string folder = AbnormalExitFixtures.NewFolder();
        RunMarkerStore store = Create(folder);
        store.Begin(7, DateTime.UtcNow, "0.14.0");

        _time.Advance(TimeSpan.FromMinutes(5));
        store.SetMode("sequencer");
        RunMarker first = JsonSerializer.Deserialize<RunMarker>(File.ReadAllText(store.PathFor(7)))!;
        Assert.Equal("sequencer", first.LastModeId);
        Assert.Equal(AbnormalExitFixtures.Now.DateTime.AddMinutes(5), first.UpdatedLocal);

        // 同じモード：書き直さない（更新時刻が進まない）
        _time.Advance(TimeSpan.FromMinutes(5));
        store.SetMode("sequencer");
        Assert.Equal(first, JsonSerializer.Deserialize<RunMarker>(File.ReadAllText(store.PathFor(7))));
        Assert.Equal(first, store.Current);
    }

    [Fact]
    public void 起動前の操作_何もしない()
    {
        string folder = AbnormalExitFixtures.NewFolder();
        RunMarkerStore store = Create(folder);

        store.SetMode("player");
        store.EndCleanly();
        store.Resume();

        Assert.Null(store.Current);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void 正常終了で印を消し_再開で書き直す()
    {
        string folder = AbnormalExitFixtures.NewFolder();
        RunMarkerStore store = Create(folder);
        store.Begin(7, DateTime.UtcNow, "0.14.0");
        store.SetMode("synth");

        store.EndCleanly();
        Assert.False(File.Exists(store.PathFor(7)));

        store.Resume();
        Assert.Equal("synth", JsonSerializer.Deserialize<RunMarker>(File.ReadAllText(store.PathFor(7)))!.LastModeId);
    }

    public static IEnumerable<object[]> HandledErrors() => new[]
    {
        new object[] { new IOException("IO") },
        new object[] { new UnauthorizedAccessException("権限") },
    };

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void 印の一覧が読めない_続けて自分の印を書く(Exception error)
    {
        string folder = AbnormalExitFixtures.NewFolder();
        var store = new RunMarkerStore(folder, _logger, _time, (_, _) => false, new FailingFiles(nameof(IFileOperations.EnumerateFiles), error));

        Assert.Empty(store.Begin(7, DateTime.UtcNow, "0.14.0"));
        Assert.Contains("WARN 前回の終了の状態を確かめられませんでした", _logger.Messages);
        Assert.True(File.Exists(store.PathFor(7)));
    }

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void 印が書けない_ログに残して続ける(Exception error)
    {
        string folder = AbnormalExitFixtures.NewFolder();
        var store = new RunMarkerStore(folder, _logger, _time, (_, _) => false, new FailingFiles(nameof(IFileOperations.WriteAllText), error));

        store.Begin(7, DateTime.UtcNow, "0.14.0");

        Assert.Contains("WARN 実行中の印を書けませんでした", _logger.Messages);
        Assert.NotNull(store.Current);
    }

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void 印が消せない_ログに残して続ける(Exception error)
    {
        string folder = AbnormalExitFixtures.NewFolder();
        AbnormalExitFixtures.WriteMarker(folder, AbnormalExitFixtures.Previous());
        var store = new RunMarkerStore(folder, _logger, _time, (_, _) => false, new FailingFiles(nameof(IFileOperations.Delete), error));

        Assert.Single(store.Begin(7, DateTime.UtcNow, "0.14.0"));
        store.EndCleanly();

        Assert.Equal(2, _logger.Messages.Count(m => m == "WARN 実行中の印を消せませんでした"));
    }

    [Theory]
    [InlineData(nameof(IFileOperations.EnumerateFiles))]
    [InlineData(nameof(IFileOperations.Move))]
    [InlineData(nameof(IFileOperations.Delete))]
    public void 想定外の例外_そのまま伝える(string failOn)
    {
        string folder = AbnormalExitFixtures.NewFolder();
        AbnormalExitFixtures.WriteMarker(folder, AbnormalExitFixtures.Previous());
        var store = new RunMarkerStore(folder, _logger, _time, (_, _) => false, new FailingFiles(failOn, new InvalidOperationException("想定外")));

        Assert.Throws<InvalidOperationException>(() => store.Begin(7, DateTime.UtcNow, "0.14.0"));
    }
}

public class AbnormalExitPolicyTests
{
    [Theory]
    [InlineData(0, true, AbnormalExitAction.None)]
    [InlineData(-1, true, AbnormalExitAction.None)]
    [InlineData(1, true, AbnormalExitAction.Reported)]
    [InlineData(2, false, AbnormalExitAction.Guide)]
    [InlineData(1, null, AbnormalExitAction.Guide)]
    public void することを決める(int count, bool? consented, AbnormalExitAction expected)
    {
        Assert.Equal(expected, AbnormalExitPolicy.Decide(count, consented));
    }

    [Fact]
    public void 読む日付_同じ日なら1日()
    {
        Assert.Equal(
            new[] { new DateOnly(2026, 12, 10) },
            AbnormalExitPolicy.LogDates(new DateTime(2026, 12, 10, 9, 0, 0), new DateTime(2026, 12, 10, 23, 0, 0)));
    }

    [Fact]
    public void 読む日付_日をまたげば起動した日から今日まで()
    {
        Assert.Equal(
            new[] { new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 11) },
            AbnormalExitPolicy.LogDates(new DateTime(2026, 12, 9, 23, 0, 0), new DateTime(2026, 12, 11, 1, 0, 0)));
    }

    [Fact]
    public void 読む日付_長すぎれば新しい方の8日だけ()
    {
        IReadOnlyList<DateOnly> dates = AbnormalExitPolicy.LogDates(new DateTime(2026, 11, 1), new DateTime(2026, 12, 11));
        Assert.Equal(AbnormalExitPolicy.MaxLogDays, dates.Count);
        Assert.Equal(new DateOnly(2026, 12, 4), dates[0]);
        Assert.Equal(new DateOnly(2026, 12, 11), dates[^1]);
    }

    [Fact]
    public void 読む日付_時計が戻っていれば起動した日だけ()
    {
        Assert.Equal(
            new[] { new DateOnly(2026, 12, 11) },
            AbnormalExitPolicy.LogDates(new DateTime(2026, 12, 11, 9, 0, 0), new DateTime(2026, 12, 10, 9, 0, 0)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ログの切り出し_空なら空(string? text)
    {
        Assert.Equal(string.Empty, AbnormalExitPolicy.ExtractSessionLog(text, DateTime.MinValue, DateTime.MaxValue));
    }

    [Fact]
    public void ログの切り出し_前回の起動の分だけ_続きの行も含める()
    {
        string log = string.Join("\r\n",
            "2026-12-10 08:59:59.999 [INFO] 前の前の起動",
            "  続き（前の前）",
            "2026-12-10 09:00:00.000 [INFO] 起動しました",
            "2026-12-10 09:10:00.000 [ERROR] 失敗",
            "System.Exception: 例外の内容",
            "   at X.Y()",
            "短い行",
            "2026-99-99 99:99:99.999 時刻のように見えるが違う",
            "2026-12-11 10:00:00.000 [INFO] 今回の起動しました",
            "  続き（今回）");

        string result = AbnormalExitPolicy.ExtractSessionLog(log, new DateTime(2026, 12, 10, 9, 0, 0), new DateTime(2026, 12, 11, 10, 0, 0));

        Assert.Equal(string.Join("\n",
            "2026-12-10 09:00:00.000 [INFO] 起動しました",
            "2026-12-10 09:10:00.000 [ERROR] 失敗",
            "System.Exception: 例外の内容",
            "   at X.Y()",
            "短い行",
            "2026-99-99 99:99:99.999 時刻のように見えるが違う"), result);
    }

    [Fact]
    public void 送る内容_印の情報とログを添える()
    {
        ProblemReport report = AbnormalExitPolicy.BuildReport(AbnormalExitFixtures.Previous(mode: "sequencer"), "ログ", "0.14.0");

        Assert.Equal("abnormal-exit", report.Category);
        Assert.Equal("前回の起動が正常に終了しませんでした（最後のモード: sequencer）", report.Summary);
        Assert.Equal("sequencer", report.Details["last_mode"]);
        Assert.Equal("0.13.0", report.Details["previous_version"]);
        Assert.Equal("0.14.0", report.Details["current_version"]);
        Assert.Equal("yes", report.Details["marker_readable"]);
        Assert.Equal("2026-12-10 09:00:00", report.Details["started"]);
        Assert.Equal("2026-12-10 09:30:00", report.Details["last_updated"]);
        Assert.Equal("ログ", report.Details["previous_log"]);
    }

    [Fact]
    public void 送る内容_読めない印は不明にする()
    {
        ProblemReport report = AbnormalExitPolicy.BuildReport(RunMarker.Unreadable, string.Empty, "0.14.0");

        Assert.Equal("前回の起動が正常に終了しませんでした（最後のモード: 不明）", report.Summary);
        Assert.Equal("不明", report.Details["previous_version"]);
        Assert.Equal("no", report.Details["marker_readable"]);
        Assert.Equal("不明", report.Details["started"]);
        Assert.Equal("不明", report.Details["last_updated"]);
    }

    [Fact]
    public void 送る内容_印がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => AbnormalExitPolicy.BuildReport(null!, "", "0.14.0"));
    }

    [Fact]
    public void 扱い_引数がnullなら例外()
    {
        var reporter = new RecordingProblemReporter();
        Assert.Throws<ArgumentNullException>(() => AbnormalExitPolicy.Handle(null!, true, reporter, _ => null, DateTime.Now, "1"));
        Assert.Throws<ArgumentNullException>(() => AbnormalExitPolicy.Handle(Array.Empty<RunMarker>(), true, null!, _ => null, DateTime.Now, "1"));
        Assert.Throws<ArgumentNullException>(() => AbnormalExitPolicy.Handle(Array.Empty<RunMarker>(), true, reporter, null!, DateTime.Now, "1"));
    }

    [Fact]
    public void 扱い_異常終了がなければ何も送らない()
    {
        var reporter = new RecordingProblemReporter();
        Assert.Equal(AbnormalExitAction.None, AbnormalExitPolicy.Handle(Array.Empty<RunMarker>(), true, reporter, _ => "x", DateTime.Now, "1"));
        Assert.Empty(reporter.Reports);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void 扱い_同意していなければ送らずに案内(bool? consented)
    {
        var reporter = new RecordingProblemReporter();
        bool read = false;
        AbnormalExitAction action = AbnormalExitPolicy.Handle(
            new[] { AbnormalExitFixtures.Previous() }, consented, reporter, _ => { read = true; return "x"; }, DateTime.Now, "1");

        Assert.Equal(AbnormalExitAction.Guide, action);
        Assert.Empty(reporter.Reports);
        Assert.False(read);
    }

    [Fact]
    public void 扱い_同意していれば日をまたいだログを集めて送る()
    {
        var reporter = new RecordingProblemReporter();
        var asked = new List<DateOnly>();
        var logs = new Dictionary<DateOnly, string?>
        {
            [new DateOnly(2026, 12, 10)] = "2026-12-10 09:00:00.000 [INFO] 起動しました\n2026-12-10 23:59:00.000 [INFO] 夜",
            [new DateOnly(2026, 12, 11)] = "2026-12-11 00:01:00.000 [INFO] 朝\n2026-12-11 10:00:00.000 [INFO] 今回の起動",
        };
        AbnormalExitAction action = AbnormalExitPolicy.Handle(
            new[] { AbnormalExitFixtures.Previous(), RunMarker.Unreadable },
            true,
            reporter,
            date =>
            {
                asked.Add(date);
                return logs[date];
            },
            new DateTime(2026, 12, 11, 10, 0, 0),
            "0.14.0");

        Assert.Equal(AbnormalExitAction.Reported, action);
        Assert.Equal(new[] { new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 11) }, asked);
        Assert.Equal(2, reporter.Reports.Count);
        Assert.Equal(
            "2026-12-10 09:00:00.000 [INFO] 起動しました\n2026-12-10 23:59:00.000 [INFO] 夜\n2026-12-11 00:01:00.000 [INFO] 朝",
            reporter.Reports[0].Details["previous_log"]);
        Assert.Equal(string.Empty, reporter.Reports[1].Details["previous_log"]);   // 読めない印は時刻が分からないのでログなし
    }

    [Fact]
    public void 扱い_ない日や空のログは飛ばし_最後の50行だけ送る()
    {
        var reporter = new RecordingProblemReporter();
        string many = string.Join('\n', Enumerable.Range(0, 60).Select(i => $"2026-12-10 10:{i:00}:00.000 [INFO] 行{i}"));
        var logs = new Dictionary<DateOnly, string?>
        {
            [new DateOnly(2026, 12, 8)] = null,
            [new DateOnly(2026, 12, 9)] = string.Empty,
            [new DateOnly(2026, 12, 10)] = many,
        };
        RunMarker previous = AbnormalExitFixtures.Previous() with { StartedLocal = new DateTime(2026, 12, 8, 0, 0, 0) };

        AbnormalExitPolicy.Handle(new[] { previous }, true, reporter, date => logs[date], new DateTime(2026, 12, 10, 23, 0, 0), "0.14.0");

        string[] sent = reporter.Reports[0].Details["previous_log"]!.Split('\n');
        Assert.Equal(CrashReportPolicy.LogTailLines, sent.Length);
        Assert.Equal("2026-12-10 10:10:00.000 [INFO] 行10", sent[0]);
        Assert.Equal("2026-12-10 10:59:00.000 [INFO] 行59", sent[^1]);
    }
}

public class ProcessLivenessTests
{
    private static readonly DateTime Start = new(2026, 12, 11, 1, 0, 0, DateTimeKind.Utc);

    [Theory]
    // 調べられない → 動いているとみなす（誤って知らせない）
    [InlineData(true, null, true)]
    // 終わっている
    [InlineData(false, null, false)]
    // 開始時刻のずれが許容内（境界 2秒を含む）
    [InlineData(false, 0.0, true)]
    [InlineData(false, 2.0, true)]
    [InlineData(false, -2.0, true)]
    // 許容を超える（番号の使い回し）
    [InlineData(false, 2.5, false)]
    [InlineData(false, -60.0, false)]
    public void 開始時刻を比べる(bool unknown, double? offsetSeconds, bool expected)
    {
        DateTime? actual = offsetSeconds is { } s ? Start.AddSeconds(s) : null;
        Assert.Equal(expected, ProcessLiveness.Matches(actual, unknown, Start));
    }

    [Fact]
    public void 自分のプロセス_開始時刻が合えば動いている()
    {
        DateTime start = ProcessLiveness.CurrentStartUtc();
        using Process self = Process.GetCurrentProcess();

        Assert.True(ProcessLiveness.IsAlive(self.Id, start));
        Assert.False(ProcessLiveness.IsAlive(self.Id, start.AddHours(-1)));
    }

    [Fact]
    public void 開始時刻が取れなければ今の時刻()
    {
        DateTime now = Start.AddHours(1);
        Assert.Equal(Start, ProcessLiveness.StartOrNow(Start, now));
        Assert.Equal(now, ProcessLiveness.StartOrNow(null, now));
    }

    [Fact]
    public void ない番号_動いていない()
    {
        Assert.False(ProcessLiveness.IsAlive(int.MaxValue, Start));
    }
}

public class LogFilesTests
{
    [Fact]
    public void 日付からファイルの場所()
    {
        Assert.Equal(Path.Combine("logs", "20261211.log"), LogFiles.PathFor("logs", new DateOnly(2026, 12, 11)));
    }

    [Fact]
    public void 書き込み中でも読める()
    {
        string path = Path.Combine(Path.GetTempPath(), "mslog_" + Guid.NewGuid() + ".log");
        File.WriteAllText(path, "一行目");
        using var writer = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);

        Assert.Equal("一行目", LogFiles.ReadShared(path));
    }

    [Fact]
    public void ないファイル_null()
    {
        Assert.Null(LogFiles.ReadShared(Path.Combine(Path.GetTempPath(), "mslog_none_" + Guid.NewGuid() + ".log")));
    }

    [Fact]
    public void フォルダを指定_読めないのでnull()
    {
        // フォルダを開こうとすると UnauthorizedAccessException になる
        Assert.Null(LogFiles.ReadShared(Path.GetTempPath()));
    }

    [Fact]
    public void 場所が空_想定外なので例外()
    {
        Assert.Throws<ArgumentException>(() => LogFiles.ReadShared(string.Empty));
    }
}

public class CleanExitUpdateClientTests
{
    private sealed class ThrowingRestart : IUpdateClient
    {
        public bool IsInstalled => true;
        public string? CurrentVersion => "1";
        public Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken) => Task.FromResult<UpdateCheckResult?>(null);
        public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) => Task.CompletedTask;
        public void ApplyAndRestart() => throw new InvalidOperationException("適用失敗");
        public void ApplyOnExit(bool restart)
        {
        }
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        var inner = new FakeUpdateClient();
        Assert.Throws<ArgumentNullException>(() => new CleanExitUpdateClient(null!, () => { }, () => { }));
        Assert.Throws<ArgumentNullException>(() => new CleanExitUpdateClient(inner, null!, () => { }));
        Assert.Throws<ArgumentNullException>(() => new CleanExitUpdateClient(inner, () => { }, null!));
    }

    [Fact]
    public async Task 再起動以外はそのまま渡す()
    {
        var inner = new FakeUpdateClient { IsInstalled = false, CurrentVersion = "0.9.0", Result = new UpdateCheckResult("1.0.0", null) };
        int calls = 0;
        var client = new CleanExitUpdateClient(inner, () => calls++, () => calls++);
        var progress = new List<int>();

        Assert.False(client.IsInstalled);
        Assert.Equal("0.9.0", client.CurrentVersion);
        Assert.Equal("1.0.0", (await client.CheckForUpdateAsync(CancellationToken.None))!.Version);
        await client.DownloadAsync(progress.Add, CancellationToken.None);
        client.ApplyOnExit(true);

        Assert.Equal(inner.ProgressSteps, progress);
        Assert.Equal(1, inner.CheckCount);
        Assert.Equal(1, inner.ApplyOnExitCount);
        Assert.True(inner.LastApplyOnExitRestart);   // 再起動するかどうかもそのまま渡す
        Assert.Equal(0, calls);   // 終了後の適用は普通の終了処理を通るので印は終了処理で消える
    }

    [Fact]
    public void 再起動_先に印を消してから適用する()
    {
        var inner = new FakeUpdateClient();
        var order = new List<string>();
        var client = new CleanExitUpdateClient(inner, () => order.Add($"消す:{inner.ApplyAndRestartCount}"), () => order.Add("書き直す"));

        client.ApplyAndRestart();

        Assert.Equal(new[] { "消す:0" }, order);
        Assert.Equal(1, inner.ApplyAndRestartCount);
    }

    [Fact]
    public void 再起動に失敗_印を書き直して例外を伝える()
    {
        var order = new List<string>();
        var client = new CleanExitUpdateClient(new ThrowingRestart(), () => order.Add("消す"), () => order.Add("書き直す"));

        Assert.Throws<InvalidOperationException>(client.ApplyAndRestart);
        Assert.Equal(new[] { "消す", "書き直す" }, order);
    }
}
