using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// 時間のかかる処理の進み具合（BackgroundTaskList・TaskProgressSummary・シェルの表示と完了の知らせ、Issue #181、詳細設計書 2.31）のテスト。
/// 判定「進み具合が分かるか」「処理が2つ以上か」「同じ値か」「終わったあとか」「最後まで終わったか」「知らせる設定か」の真・偽を確かめる。
/// </summary>
public class BackgroundTasksTests
{
    private readonly MemorySettingsStore _settings = new();

    private ShellViewModel CreateShell()
    {
        var shell = new ShellViewModel(new[] { new FakeMode("player", 10) }, _settings, new UpdateCoordinator(new FakeUpdateClient()), new ImmediateDispatcher(), new RecordingLogger(), "0.15.0");
        shell.Initialize();
        return shell;
    }

    // ───────────── 一覧と1つの処理 ─────────────

    [Fact]
    public void 始めると一覧に入り_初めは進み具合が分からない()
    {
        var list = new BackgroundTaskList();
        int changed = 0;
        list.Changed += (_, _) => changed++;

        IBackgroundTask task = list.Start("書き出し");

        Assert.Same(task, Assert.Single(list.Running));
        Assert.Equal("書き出し", task.Name);
        Assert.Null(task.Fraction);
        Assert.Equal(1, changed);
        Assert.Equal(new TaskProgressSummary(TaskProgressState.Indeterminate, 0, "書き出し…"), list.Summary);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void 名前がないと始められない(string? name)
    {
        var list = new BackgroundTaskList();
        Assert.ThrowsAny<ArgumentException>(() => list.Start(name!));
        Assert.Empty(list.Running);
    }

    [Theory]
    [InlineData(0.45, 0.45)]
    [InlineData(-0.5, 0.0)]    // 0 未満は 0
    [InlineData(1.5, 1.0)]     // 1 を超えたら 1
    [InlineData(double.NaN, null)]   // 分からない
    public void 進み具合は0から1に丸め_NaNは分からない(double reported, double? expected)
    {
        var list = new BackgroundTaskList();
        IBackgroundTask task = list.Start("書き出し");
        task.Report(0.2);

        task.Report(reported);

        Assert.Equal(expected, task.Fraction);
    }

    [Fact]
    public void 同じ進み具合と終わったあとの知らせは無視する()
    {
        var list = new BackgroundTaskList();
        IBackgroundTask task = list.Start("書き出し");
        int changed = 0;
        list.Changed += (_, _) => changed++;

        task.Report(0.5);
        task.Report(0.5);                 // 同じ値（偽→無視）
        task.Report(double.NaN);
        task.Report(double.NaN);          // 分からないのまま
        Assert.Equal(2, changed);

        task.Dispose();
        task.Report(0.9);                 // 終わったあと
        Assert.Equal(3, changed);
        Assert.Null(task.Fraction);
    }

    [Fact]
    public void 最後まで終わったら知らせ_そのあとの破棄は何もしない()
    {
        var list = new BackgroundTaskList();
        IBackgroundTask task = list.Start("パート分離");
        var completed = new List<IBackgroundTask>();
        list.Completed += (_, t) => completed.Add(t);
        int changed = 0;
        list.Changed += (_, _) => changed++;

        task.Complete();
        task.Dispose();
        task.Complete();

        Assert.Same(task, Assert.Single(completed));
        Assert.Equal(1, changed);
        Assert.Empty(list.Running);
        Assert.Same(TaskProgressSummary.None, list.Summary);
    }

    [Fact]
    public void 中止_失敗は破棄だけで_終わった知らせは出さない()
    {
        var list = new BackgroundTaskList();
        IBackgroundTask task = list.Start("URL 取り込み");
        int completed = 0;
        list.Completed += (_, _) => completed++;

        task.Dispose();
        task.Dispose();

        Assert.Equal(0, completed);
        Assert.Empty(list.Running);
    }

    [Fact]
    public void 知らせる先がなくても動く()
    {
        var list = new BackgroundTaskList();
        IBackgroundTask task = list.Start("書き出し");
        task.Report(0.3);
        task.Complete();
        list.Start("変換").Dispose();
        Assert.Empty(list.Running);
    }

    [Fact]
    public void 何もしない窓口は一覧を持たず知らせない()
    {
        IBackgroundTask task = NullBackgroundTasks.Instance.Start("書き出し");
        task.Report(0.5);
        Assert.Equal(0.5, task.Fraction);
        task.Complete();
        task.Dispose();
        Assert.Equal("書き出し", task.Name);
    }

    // ───────────── まとめ ─────────────

    [Fact]
    public void まとめ_処理がなければ出さない()
    {
        Assert.Same(TaskProgressSummary.None, TaskProgressSummary.Of(Array.Empty<IBackgroundTask>()));
        Assert.Equal(TaskProgressState.None, TaskProgressSummary.None.State);
        Assert.Equal(string.Empty, TaskProgressSummary.None.Text);
        Assert.Equal(string.Empty, TaskProgressSummary.None.BadgeText);
        Assert.Throws<ArgumentNullException>(() => TaskProgressSummary.Of(null!));
    }

    /// <summary>複数条件：進み具合が分かるか × 処理が2つ以上か。いちばん先に始めたものを出す。</summary>
    [Theory]
    [InlineData(true, false, TaskProgressState.Normal, "書き出し 45%", "45%")]
    [InlineData(true, true, TaskProgressState.Normal, "書き出し 45%（ほか 1 件）", "45%")]
    [InlineData(false, false, TaskProgressState.Indeterminate, "書き出し…", "…")]
    [InlineData(false, true, TaskProgressState.Indeterminate, "書き出し…（ほか 1 件）", "…")]
    public void まとめ_進み具合が分かるか_ほかの処理があるか(bool known, bool others, TaskProgressState state, string text, string badge)
    {
        var list = new BackgroundTaskList();
        IBackgroundTask first = list.Start("書き出し");
        if (known)
        {
            first.Report(0.459);
        }

        if (others)
        {
            list.Start("パート分離").Report(0.9);
        }

        TaskProgressSummary summary = list.Summary;

        Assert.Equal(state, summary.State);
        Assert.Equal(known ? 0.459 : 0, summary.Value);
        Assert.Equal(text, summary.Text);
        Assert.Equal(badge, summary.BadgeText);
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.999, 99)]   // 切り捨て（終わる前に 100% と出さない）
    [InlineData(1.0, 100)]
    public void 割合は切り捨て(double value, int percent) => Assert.Equal(percent, TaskProgressSummary.Percent(value));

    [Fact]
    public void 先の処理が終わったら次の処理を出す()
    {
        var list = new BackgroundTaskList();
        IBackgroundTask first = list.Start("書き出し");
        list.Start("パート分離").Report(0.25);

        first.Complete();

        Assert.Equal("パート分離 25%", list.Summary.Text);
    }

    [Fact]
    public void アイコンに出さない部品は何もしない()
    {
        UnsupportedAppIconProgress.Instance.Show(TaskProgressSummary.None);
        UnsupportedAppIconProgress.Instance.RequestAttention();
    }

    // ───────────── シェル ─────────────

    [Fact]
    public void シェル_進み具合をステータスバーに出し_変わったら画面へ知らせる()
    {
        ShellViewModel shell = CreateShell();
        var list = new BackgroundTaskList();
        shell.UseTasks(list);
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Same(list, shell.Tasks);
        Assert.False(shell.HasTaskProgress);

        IBackgroundTask task = list.Start("書き出し");
        Assert.True(shell.HasTaskProgress);
        Assert.True(shell.IsTaskProgressIndeterminate);
        Assert.Equal("書き出し…", shell.TaskProgressText);
        Assert.Contains(nameof(ShellViewModel.TaskProgress), changed);
        Assert.Contains(nameof(ShellViewModel.TaskProgressPercent), changed);

        task.Report(0.5);
        Assert.False(shell.IsTaskProgressIndeterminate);
        Assert.Equal(50, shell.TaskProgressPercent);
        Assert.Equal("書き出し 50%", shell.TaskProgressText);
        Assert.Equal(TaskProgressState.Normal, shell.TaskProgress.State);

        task.Dispose();
        Assert.False(shell.HasTaskProgress);
        Assert.Equal(string.Empty, shell.TaskProgressText);
    }

    [Fact]
    public void シェル_まとめが同じなら画面へ知らせない()
    {
        ShellViewModel shell = CreateShell();
        shell.Tasks.Start("書き出し").Report(0.5);
        IBackgroundTask second = shell.Tasks.Start("パート分離");
        int changed = 0;
        shell.PropertyChanged += (_, _) => changed++;

        second.Report(0.9);   // 出しているのは先の処理なので、まとめは変わらない

        Assert.Equal(0, changed);
        Assert.Equal("書き出し 50%（ほか 1 件）", shell.TaskProgressText);
    }

    /// <summary>複数条件：最後まで終わったか × 知らせる設定か。</summary>
    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    [InlineData(false, false, 0)]
    public void シェル_終わったら設定に従ってタスクバーで知らせる(bool completed, bool notify, int expected)
    {
        _settings.Sections[ModeIds.App] = new AppSettings { NotifyWhenTaskFinished = notify };
        ShellViewModel shell = CreateShell();
        int attention = 0;
        shell.AttentionRequested += (_, _) => attention++;
        IBackgroundTask task = shell.Tasks.Start("書き出し");

        if (completed)
        {
            task.Complete();
        }
        else
        {
            task.Dispose();
        }

        Assert.Equal(expected, attention);
    }

    [Fact]
    public void シェル_受け取る先がなくても終わった知らせで落ちない()
    {
        ShellViewModel shell = CreateShell();
        shell.Tasks.Start("書き出し").Complete();
        Assert.False(shell.HasTaskProgress);
    }

    [Fact]
    public void シェル_一覧を差し替えたら前の一覧の知らせは受けない()
    {
        ShellViewModel shell = CreateShell();
        BackgroundTaskList old = shell.Tasks;
        IBackgroundTask running = old.Start("書き出し");
        var list = new BackgroundTaskList();
        list.Start("パート分離");
        int attention = 0;
        shell.AttentionRequested += (_, _) => attention++;

        shell.UseTasks(list);

        Assert.Equal("パート分離…", shell.TaskProgressText);   // 差し替えたらすぐ新しい一覧を出す
        running.Complete();
        Assert.Equal(0, attention);
        Assert.Equal("パート分離…", shell.TaskProgressText);
        Assert.Throws<ArgumentNullException>(() => shell.UseTasks(null!));
    }

    // ───────────── 設定 ─────────────

    [Fact]
    public void 設定_既定は知らせる()
    {
        Assert.True(new AppSettings().NotifyWhenTaskFinished);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 設定画面_保存した値を出し_変えた値を保存する(bool saved)
    {
        var vm = new SettingsViewModel(new AppSettings { NotifyWhenTaskFinished = saved }, Array.Empty<DeviceChoice>(), Array.Empty<string>());
        Assert.Equal(saved, vm.NotifyWhenTaskFinished);
        Assert.Equal(saved, vm.ToSettings().NotifyWhenTaskFinished);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.NotifyWhenTaskFinished = !saved;

        Assert.Equal(!saved, vm.ToSettings().NotifyWhenTaskFinished);
        Assert.Contains(nameof(SettingsViewModel.NotifyWhenTaskFinished), changed);
    }
}
