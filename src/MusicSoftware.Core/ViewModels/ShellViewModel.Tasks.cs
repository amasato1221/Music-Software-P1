using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.ViewModels;

/// <summary>
/// 時間のかかる処理の進み具合（Issue #181、詳細設計書 2.31）。実行中の処理をステータスバーの共通の場所と
/// タスクバー（Mac は Dock）に出し、終わったら設定がオンならタスクバーの点滅（Mac は Dock が跳ねる）で知らせる（終わった文はモードがお知らせで出し、履歴に残る）。
/// </summary>
public sealed partial class ShellViewModel
{
    private BackgroundTaskList _tasks = new();
    private TaskProgressSummary _taskProgress = TaskProgressSummary.None;

    /// <summary>実行中の処理の一覧（App がモードに配るものを <see cref="UseTasks"/> で渡す）</summary>
    public BackgroundTaskList Tasks => _tasks;

    /// <summary>実行中の処理のまとめ（タスクバー・Dock に出す）</summary>
    public TaskProgressSummary TaskProgress => _taskProgress;

    /// <summary>実行中の処理があるか（ステータスバーの進み具合の表示）</summary>
    public bool HasTaskProgress => _taskProgress.State != TaskProgressState.None;

    /// <summary>ステータスバーの進み具合の文（「書き出し 45%」。なければ空）</summary>
    public string TaskProgressText => _taskProgress.Text;

    /// <summary>ステータスバーの進み具合の棒（0～100）</summary>
    public double TaskProgressPercent => _taskProgress.Value * 100;

    /// <summary>進み具合が分からない処理か（棒を動かし続ける）</summary>
    public bool IsTaskProgressIndeterminate => _taskProgress.State == TaskProgressState.Indeterminate;

    /// <summary>
    /// 処理が終わり、知らせる設定がオンのとき（画面側が、アプリが手前になければタスクバーを点滅・Dock を跳ねさせる）。
    /// </summary>
    public event EventHandler? AttentionRequested;

    /// <summary>App がモードに配った一覧を表示する（起動時に1回。前の一覧の知らせは外す）。</summary>
    /// <param name="tasks">実行中の処理の一覧</param>
    public void UseTasks(BackgroundTaskList tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        _tasks.Changed -= OnTasksChanged;
        _tasks.Completed -= OnTaskCompleted;
        _tasks = tasks;
        _tasks.Changed += OnTasksChanged;
        _tasks.Completed += OnTaskCompleted;
        OnTasksChanged(this, EventArgs.Empty);
    }

    private void InitializeTasks()
    {
        _tasks.Changed += OnTasksChanged;
        _tasks.Completed += OnTaskCompleted;
    }

    private void OnTasksChanged(object? sender, EventArgs e)
    {
        TaskProgressSummary summary = _tasks.Summary;
        if (summary == _taskProgress)
        {
            return;
        }

        _taskProgress = summary;
        OnPropertyChanged(nameof(TaskProgress));
        OnPropertyChanged(nameof(HasTaskProgress));
        OnPropertyChanged(nameof(TaskProgressText));
        OnPropertyChanged(nameof(TaskProgressPercent));
        OnPropertyChanged(nameof(IsTaskProgressIndeterminate));
    }

    // 終わったときの文はモードがお知らせで出す（履歴に残る）。ここでは設定がオンなら画面側にタスクバーで知らせてもらう
    private void OnTaskCompleted(object? sender, IBackgroundTask task)
    {
        if (_appSettings.NotifyWhenTaskFinished)
        {
            AttentionRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
