using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Automation;

/// <summary>レーンの点の並びを入れ替える操作（点の追加・移動・削除・線の描画・記録）。</summary>
public sealed class SetAutomationPointsCommand : IEditCommand
{
    private readonly AutomationLane _lane;
    private readonly AutomationPoint[] _before;
    private readonly AutomationPoint[] _after;

    /// <summary>作成する。</summary>
    /// <param name="lane">レーン</param>
    /// <param name="before">変更前の点（元に戻すときに使う）</param>
    /// <param name="after">変更後の点</param>
    /// <param name="name">操作の名前</param>
    public SetAutomationPointsCommand(AutomationLane lane, IEnumerable<AutomationPoint> before, IEnumerable<AutomationPoint> after, string name)
    {
        _lane = lane ?? throw new ArgumentNullException(nameof(lane));
        _before = (before ?? throw new ArgumentNullException(nameof(before))).ToArray();
        _after = (after ?? throw new ArgumentNullException(nameof(after))).ToArray();
        Name = name;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public void Execute() => _lane.Points = _after.ToList();

    /// <inheritdoc />
    public void Undo() => _lane.Points = _before.ToList();
}

/// <summary>トラックにレーンを加える操作。</summary>
public sealed class AddAutomationLaneCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly AutomationLane _lane;

    /// <summary>作成する。</summary>
    public AddAutomationLaneCommand(SequencerTrack track, AutomationLane lane)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _lane = lane ?? throw new ArgumentNullException(nameof(lane));
    }

    /// <inheritdoc />
    public string Name => "オートメーションの追加";

    /// <inheritdoc />
    public void Execute() => _track.Automation.Add(_lane);

    /// <inheritdoc />
    public void Undo() => _track.Automation.Remove(_lane);
}

/// <summary>トラックからレーンを消す操作（元に戻すと同じ場所に戻る）。</summary>
public sealed class RemoveAutomationLaneCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly AutomationLane _lane;
    private int _index = -1;

    /// <summary>作成する。</summary>
    public RemoveAutomationLaneCommand(SequencerTrack track, AutomationLane lane)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _lane = lane ?? throw new ArgumentNullException(nameof(lane));
    }

    /// <inheritdoc />
    public string Name => "オートメーションの削除";

    /// <inheritdoc />
    public void Execute()
    {
        _index = _track.Automation.IndexOf(_lane);
        _track.Automation.Remove(_lane);
    }

    /// <inheritdoc />
    public void Undo()
    {
        if (_index < 0)
        {
            return;
        }

        _track.Automation.Insert(Math.Min(_index, _track.Automation.Count), _lane);
    }
}

/// <summary>記録した動き（複数のレーンにまたがることがある）をまとめて1回で元に戻せるようにする操作。</summary>
public sealed class RecordAutomationCommand : IEditCommand
{
    private readonly IEditCommand[] _parts;

    /// <summary>作成する。</summary>
    /// <param name="parts">レーンの追加・レーンごとの点の変更（この順に実行し、逆の順に元に戻す）</param>
    public RecordAutomationCommand(IEnumerable<IEditCommand> parts)
    {
        _parts = (parts ?? throw new ArgumentNullException(nameof(parts))).ToArray();
    }

    /// <inheritdoc />
    public string Name => "オートメーションの記録";

    /// <summary>含む操作の数</summary>
    public int Count => _parts.Length;

    /// <inheritdoc />
    public void Execute()
    {
        foreach (IEditCommand part in _parts)
        {
            part.Execute();
        }
    }

    /// <inheritdoc />
    public void Undo()
    {
        for (int i = _parts.Length - 1; i >= 0; i--)
        {
            _parts[i].Undo();
        }
    }
}
