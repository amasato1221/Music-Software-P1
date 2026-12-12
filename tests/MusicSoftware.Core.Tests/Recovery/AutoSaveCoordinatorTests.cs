using MusicSoftware.Core.Recovery;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests.Recovery;

/// <summary>
/// 自動保存のまとめ役（AutoSaveCoordinator）、復元の確認画面（RecoveryViewModel）、間隔の設定のテスト（Issue #104）。
/// 複合条件の組み合わせは docs/tests/自動保存_テスト仕様書.md の MCC 表を参照。
/// </summary>
public sealed class AutoSaveCoordinatorTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc);
    private static readonly ProcessIdentity Self = new(500, Start);
    private static readonly ProcessIdentity OldRun = new(400, Start.AddDays(-1));

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "msautosave_" + Guid.NewGuid(), "autosave");
    private readonly RecordingLogger _logger = new();
    private readonly FakeSource _seq = new("sequencer", "シーケンサー");
    private readonly FakeSource _sampler = new("sampler", "サンプラー");

    public void Dispose()
    {
        string parent = Path.GetDirectoryName(_folder)!;
        if (Directory.Exists(parent))
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    private AutoSaveStore Store => new(_folder, _logger);

    private AutoSaveCoordinator Create(AutoSaveStore? store = null) => new(new IAutoSaveSource[] { _seq, _sampler }, store ?? Store, Self, Start, _logger);

    private string[] Files() => Directory.Exists(_folder)
        ? Directory.GetFiles(_folder).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToArray()
        : Array.Empty<string>();

    private List<RecoveryItem> Remaining() => Store.FindRecoverable(_ => false).Where(i => i.Owner == Self).ToList();

    /// <summary>前回の起動（終了していない）が残したコピーを置く。</summary>
    private void LeaveOldCopy(ProcessIdentity owner, string id, string name, string content, DateTime savedUtc, string? original = null) =>
        Store.Write(owner, id, name, new AutoSaveSnapshot(content, ".msproj", original), savedUtc);

    // ───── 作成 ─────

    [Fact]
    public void 作成_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new AutoSaveCoordinator(null!, Store, Self, Start));
        Assert.Throws<ArgumentNullException>(() => new AutoSaveCoordinator(Array.Empty<IAutoSaveSource>(), null!, Self, Start));
        Assert.Throws<ArgumentNullException>(() => new AutoSaveCoordinator(Array.Empty<IAutoSaveSource>(), Store, null!, Start));
        Assert.Empty(new AutoSaveCoordinator(Array.Empty<IAutoSaveSource>(), Store, Self, Start).Sources);
    }

    // ───── 間隔（MCC: 間隔が0以下 × 間隔に達していない） ─────

    [Theory]
    [InlineData(0, 10, false)]   // オフ（経過に関係なく保存しない）
    [InlineData(-1, 10, false)]  // 想定外の負の値もオフ扱い
    [InlineData(3, 2, false)]    // オン・まだ間隔に達していない
    [InlineData(3, 3, true)]     // オン・ちょうど間隔
    [InlineData(3, 4, true)]     // オン・間隔を過ぎた
    public void 間隔_オンで間隔が過ぎたときだけ保存する(int interval, int elapsedMinutes, bool expected)
    {
        _seq.Dirty = true;
        AutoSaveCoordinator c = Create();
        Assert.Equal(expected, c.Tick(Start.AddMinutes(elapsedMinutes), interval));
        Assert.Equal(expected ? 1 : 0, _seq.Captures);
    }

    [Fact]
    public void 間隔_保存した時刻から次の間隔を数える()
    {
        _seq.Dirty = true;
        AutoSaveCoordinator c = Create();
        Assert.True(c.Tick(Start.AddMinutes(3), 3));
        Assert.False(c.Tick(Start.AddMinutes(5), 3));
        Assert.True(c.Tick(Start.AddMinutes(6), 3));
    }

    // ───── モードごとの判定 ─────

    [Fact]
    public void 保存_変更なしで書いていない_何もしない()
    {
        Create().SaveNow(Start);
        Assert.Equal(0, _seq.Captures);
        Assert.Empty(Files());
    }

    [Fact]
    public void 保存_変更あり_書く_変更なしになったら消す()
    {
        AutoSaveCoordinator c = Create();
        _seq.Dirty = true;
        _seq.Content = "曲1";
        c.SaveNow(Start.AddMinutes(1));
        RecoveryItem item = Assert.Single(Remaining());
        Assert.Equal("曲1", Store.ReadContent(item));
        Assert.Equal("C:/曲/元.msproj", item.OriginalPath);

        _seq.Dirty = false; // 保存した
        c.SaveNow(Start.AddMinutes(2));
        Assert.Empty(Files());
    }

    [Fact]
    public void 保存_中身が同じなら書き直さない_変わったら書き直す()
    {
        AutoSaveCoordinator c = Create();
        _seq.Dirty = true;
        c.SaveNow(Start.AddMinutes(1));
        c.SaveNow(Start.AddMinutes(2));
        Assert.Equal(Start.AddMinutes(1), Assert.Single(Remaining()).SavedUtc);

        _seq.Content = "曲2";
        c.SaveNow(Start.AddMinutes(3));
        Assert.Equal(Start.AddMinutes(3), Assert.Single(Remaining()).SavedUtc);
    }

    [Fact]
    public void 保存_録音中などは前のコピーを残して書かない()
    {
        AutoSaveCoordinator c = Create();
        _seq.Dirty = true;
        c.SaveNow(Start.AddMinutes(1));
        _seq.Busy = true;
        _seq.Content = "録音中";
        c.SaveNow(Start.AddMinutes(2));
        Assert.Equal(1, _seq.Captures);
        Assert.Equal(Start.AddMinutes(1), Assert.Single(Remaining()).SavedUtc);
    }

    [Fact]
    public void 保存_1つのモードで失敗しても_ほかのモードは保存してログに残す()
    {
        AutoSaveCoordinator c = Create();
        _seq.Dirty = true;
        _seq.CaptureError = new InvalidOperationException("壊れた");
        _sampler.Dirty = true;
        c.SaveNow(Start);
        Assert.Equal("sampler", Assert.Single(Remaining()).SourceId);
        Assert.Equal("WARN 自動保存できませんでした（シーケンサー）", Assert.Single(_logger.Messages));
    }

    // ───── 正常終了 ─────

    [Fact]
    public void 正常終了_この起動の分だけ消す_前回の分は残す()
    {
        LeaveOldCopy(OldRun, "sequencer", "シーケンサー", "前回", Start.AddDays(-1));
        AutoSaveCoordinator c = Create();
        _seq.Dirty = true;
        _sampler.Dirty = true;
        c.SaveNow(Start);
        c.CompleteCleanExit();
        Assert.Equal(new[] { "sequencer-400.autosave.json", "sequencer-400.msproj" }, Files());

        // 終了後に保存し直しても、消したことを覚えている（同じ中身でも書き直す）
        c.SaveNow(Start.AddMinutes(1));
        Assert.Equal(2, Remaining().Count(i => i.Owner == Self));
    }

    [Theory]
    [MemberData(nameof(AutoSaveStoreTests.HandledErrors), MemberType = typeof(AutoSaveStoreTests))]
    public void 正常終了_消せなくてもログに残して続ける(Exception error)
    {
        _seq.Dirty = true;
        Create().SaveNow(Start);
        Create(new AutoSaveStore(_folder, _logger, new FailingFiles("Delete", error))).CompleteCleanExit();
        Assert.Equal(
            new[] { "WARN 自動保存のコピーを消せませんでした（シーケンサー）" },
            _logger.Messages.Distinct());
    }

    // ───── 復元 ─────

    [Fact]
    public void 復元_モードごとに一番新しいものを開き_古いものも捨てる()
    {
        LeaveOldCopy(new ProcessIdentity(1, Start), "sequencer", "シーケンサー", "古い", Start.AddMinutes(1));
        LeaveOldCopy(new ProcessIdentity(2, Start), "sequencer", "シーケンサー", "新しい", Start.AddMinutes(5), "C:/曲/b.msproj");
        LeaveOldCopy(new ProcessIdentity(3, Start), "sampler", "サンプラー", "キット", Start.AddMinutes(2));

        RecoveryOutcome outcome = Create().Restore(Store.FindRecoverable(_ => false));

        Assert.Equal(new[] { "sequencer", "sampler" }, outcome.RestoredSourceIds);
        Assert.Empty(outcome.FailedNames);
        Assert.Equal(("新しい", "C:/曲/b.msproj"), Assert.Single(_seq.Restored));
        Assert.Equal(("キット", (string?)null), Assert.Single(_sampler.Restored));
        Assert.Empty(Files());
    }

    [Fact]
    public void 復元_対応するモードがない_失敗として残す()
    {
        LeaveOldCopy(OldRun, "recorder", "録音", "x", Start);
        RecoveryOutcome outcome = Create().Restore(Store.FindRecoverable(_ => false));
        Assert.Empty(outcome.RestoredSourceIds);
        Assert.Equal(new[] { "録音" }, outcome.FailedNames);
        Assert.Equal(2, Files().Length);
    }

    [Fact]
    public void 復元_モードが開けなかった_失敗として残す()
    {
        LeaveOldCopy(OldRun, "sequencer", "シーケンサー", "x", Start);
        _seq.RestoreResult = false;
        RecoveryOutcome outcome = Create().Restore(Store.FindRecoverable(_ => false));
        Assert.Equal(new[] { "シーケンサー" }, outcome.FailedNames);
        Assert.Equal(2, Files().Length);
        Assert.Empty(_logger.Messages);
    }

    [Fact]
    public void 復元_中身が壊れていて例外_失敗として残しログに残す()
    {
        LeaveOldCopy(OldRun, "sequencer", "シーケンサー", "x", Start);
        _seq.RestoreError = new FormatException("壊れた");
        RecoveryOutcome outcome = Create().Restore(Store.FindRecoverable(_ => false));
        Assert.Equal(new[] { "シーケンサー" }, outcome.FailedNames);
        Assert.Equal(2, Files().Length);
        Assert.Equal("WARN 前回の作業を復元できませんでした（シーケンサー）", Assert.Single(_logger.Messages));
    }

    [Theory]
    [MemberData(nameof(AutoSaveStoreTests.HandledErrors), MemberType = typeof(AutoSaveStoreTests))]
    public void 捨てる_消せなくてもログに残して続ける(Exception error)
    {
        LeaveOldCopy(new ProcessIdentity(1, Start), "sequencer", "シーケンサー", "x", Start);
        LeaveOldCopy(new ProcessIdentity(2, Start), "sampler", "サンプラー", "y", Start);
        IReadOnlyList<RecoveryItem> items = Store.FindRecoverable(_ => false);
        Create(new AutoSaveStore(_folder, _logger, new FailingFiles("Delete", error))).Discard(items);
        Assert.Equal(2, _logger.Messages.Count);
    }

    [Fact]
    public void 復元と捨てる_引数がnull_例外()
    {
        AutoSaveCoordinator c = Create();
        Assert.Throws<ArgumentNullException>(() => c.Restore(null!));
        Assert.Throws<ArgumentNullException>(() => c.Discard(null!));
        Assert.Throws<ArgumentNullException>(() => c.Resolve(RecoveryChoice.Later, null!));
    }

    // ───── 確認画面で選んだもの ─────

    [Fact]
    public void 選択_復元する()
    {
        LeaveOldCopy(OldRun, "sequencer", "シーケンサー", "x", Start);
        RecoveryOutcome outcome = Create().Resolve(RecoveryChoice.Restore, Store.FindRecoverable(_ => false));
        Assert.Equal(new[] { "sequencer" }, outcome.RestoredSourceIds);
        Assert.Empty(Files());
    }

    [Fact]
    public void 選択_捨てる()
    {
        LeaveOldCopy(OldRun, "sequencer", "シーケンサー", "x", Start);
        RecoveryOutcome outcome = Create().Resolve(RecoveryChoice.Discard, Store.FindRecoverable(_ => false));
        Assert.Same(RecoveryOutcome.Empty, outcome);
        Assert.Empty(_seq.Restored);
        Assert.Empty(Files());
    }

    [Fact]
    public void 選択_今は開かない_コピーを残す()
    {
        LeaveOldCopy(OldRun, "sequencer", "シーケンサー", "x", Start);
        RecoveryOutcome outcome = Create().Resolve(RecoveryChoice.Later, Store.FindRecoverable(_ => false));
        Assert.Same(RecoveryOutcome.Empty, outcome);
        Assert.Empty(_seq.Restored);
        Assert.Equal(2, Files().Length);
    }

    // ───── 確認画面 ─────

    [Theory]
    [InlineData(false, "前回保存していない作業が残っています。")]
    [InlineData(true, "前回は正常に終了しませんでした。保存していない作業が残っています。")]
    public void 画面_見出しは異常終了かどうかで変える(bool crashed, string heading)
    {
        var vm = new RecoveryViewModel(Array.Empty<RecoveryItem>(), crashed);
        Assert.Equal(crashed, vm.PreviousRunCrashed);
        Assert.Equal(heading, vm.Heading);
        Assert.Contains("次の起動でもう一度お聞きします", vm.Message);
        Assert.Empty(vm.Rows);
        Assert.Null(vm.CrashGuide);
        Assert.False(vm.ShowFeedbackOption);
    }

    // MCC：案内を出すか × 意見送信の画面を開けるか
    [Theory]
    [InlineData(false, false, null, false)]
    [InlineData(false, true, null, false)]
    [InlineData(true, false, RecoveryViewModel.CrashGuideTextWithoutFeedback, false)]
    [InlineData(true, true, RecoveryViewModel.CrashGuideText, true)]
    public void 画面_異常終了の案内と意見送信の選択(bool showGuide, bool canSend, string? guide, bool option)
    {
        var vm = new RecoveryViewModel(Array.Empty<RecoveryItem>(), true, showGuide, canSend);
        Assert.Equal(guide, vm.CrashGuide);
        Assert.Equal(option, vm.ShowFeedbackOption);
        Assert.False(vm.OpenFeedbackAfterClose);
        vm.OpenFeedbackAfterClose = true;
        Assert.True(vm.OpenFeedbackAfterClose);
    }

    [Fact]
    public void 画面_一覧はモード名と作業名とPCの時刻()
    {
        LeaveOldCopy(OldRun, "sequencer", "シーケンサー", "x", new DateTime(2026, 12, 11, 15, 5, 0, DateTimeKind.Utc), "C:/曲/b.msproj");
        LeaveOldCopy(Self with { ProcessId = 9 }, "sampler", "サンプラー", "y", new DateTime(2026, 12, 11, 14, 0, 0, DateTimeKind.Utc));
        IReadOnlyList<RecoveryItem> items = Store.FindRecoverable(_ => false);
        TimeZoneInfo tokyo = TimeZoneInfo.CreateCustomTimeZone("テスト+9", TimeSpan.FromHours(9), "テスト+9", "テスト+9");

        var vm = new RecoveryViewModel(items, false, timeZone: tokyo);

        Assert.Same(items, vm.Items);
        Assert.Equal(
            new[] { new RecoveryRow("シーケンサー", "b.msproj", "12/12 00:05"), new RecoveryRow("サンプラー", "無題", "12/11 23:00") },
            vm.Rows);
        Assert.Equal(2, new RecoveryViewModel(items, false).Rows.Count); // 時間帯を省くと PC の時間帯
        Assert.Throws<ArgumentNullException>(() => new RecoveryViewModel(null!, false));
    }

    // ───── 間隔の設定 ─────

    [Theory]
    [InlineData(1, "1 分ごと")]
    [InlineData(3, "3 分ごと（おすすめ）")]
    [InlineData(30, "30 分ごと")]
    [InlineData(0, "しない")]
    [InlineData(7, "3 分ごと（おすすめ）")]   // 選択肢にない値は既定
    [InlineData(-5, "3 分ごと（おすすめ）")]
    public void 設定_間隔の選択肢(int minutes, string name)
    {
        Assert.Equal(name, AutoSaveIntervalChoice.Find(minutes).ToString());
    }

    [Fact]
    public void 設定_既定は3分_設定画面で変えて保存できる()
    {
        Assert.Equal(3, new AppSettings().AutoSaveMinutes);
        var vm = new SettingsViewModel(new AppSettings { AutoSaveMinutes = 10 }, Array.Empty<DeviceChoice>(), Array.Empty<string>());
        Assert.Equal(10, vm.AutoSaveInterval.Minutes);
        Assert.Equal(AutoSaveIntervalChoice.All, vm.AutoSaveIntervals);

        vm.AutoSaveInterval = AutoSaveIntervalChoice.Find(0);
        Assert.Equal(0, vm.ToSettings().AutoSaveMinutes);

        vm.AutoSaveInterval = null!;
        Assert.Equal(3, vm.ToSettings().AutoSaveMinutes);
    }

    /// <summary>自動保存に対応したモードの代わり。</summary>
    private sealed class FakeSource : IAutoSaveSource
    {
        public FakeSource(string id, string name)
        {
            AutoSaveId = id;
            AutoSaveName = name;
        }

        public string AutoSaveId { get; }

        public string AutoSaveName { get; }

        public bool Dirty { get; set; }

        public bool Busy { get; set; }

        public string Content { get; set; } = "曲";

        public Exception? CaptureError { get; set; }

        public bool RestoreResult { get; set; } = true;

        public Exception? RestoreError { get; set; }

        public int Captures { get; private set; }

        public List<(string Content, string? Original)> Restored { get; } = new();

        public bool HasUnsavedChanges => Dirty;

        public bool IsAutoSaveBusy => Busy;

        public AutoSaveSnapshot CaptureAutoSave()
        {
            Captures++;
            if (CaptureError is not null)
            {
                throw CaptureError;
            }

            return new AutoSaveSnapshot(Content, ".msproj", "C:/曲/元.msproj");
        }

        public bool RestoreAutoSave(string content, string? originalPath)
        {
            if (RestoreError is not null)
            {
                throw RestoreError;
            }

            Restored.Add((content, originalPath));
            return RestoreResult;
        }
    }
}
