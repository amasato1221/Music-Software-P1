using MusicSoftware.Core.Services;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>時間のかかる処理の一覧（Issue #181）で起きたことを残す。</summary>
internal sealed class TaskLog
{
    public TaskLog(BackgroundTaskList tasks)
    {
        tasks.Changed += (_, _) => Texts.Add(tasks.Summary.Text);
        tasks.Completed += (_, t) => Completed.Add(t.Name);
        Tasks = tasks;
    }

    public BackgroundTaskList Tasks { get; }

    /// <summary>変わるたびのステータスバーの文</summary>
    public List<string> Texts { get; } = new();

    /// <summary>最後まで終わった処理の名前</summary>
    public List<string> Completed { get; } = new();

    /// <summary>出した処理の名前（ステータスバーの文の頭）</summary>
    public bool Showed(string name) => Texts.Any(t => t.StartsWith(name, StringComparison.Ordinal));
}
