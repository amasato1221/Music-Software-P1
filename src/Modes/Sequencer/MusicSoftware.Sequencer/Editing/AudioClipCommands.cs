using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Editing;

/// <summary>音声クリップを動かす操作。</summary>
public sealed class MoveClipCommand : IEditCommand
{
    private readonly AudioClipRegion _clip;
    private readonly long _before;
    private readonly long _after;

    /// <summary>作成する。</summary>
    /// <param name="clip">動かすクリップ</param>
    /// <param name="before">動かす前の位置</param>
    /// <param name="after">動かした後の位置（0以上）</param>
    public MoveClipCommand(AudioClipRegion clip, long before, long after)
    {
        _clip = clip ?? throw new ArgumentNullException(nameof(clip));
        _before = before;
        _after = Math.Max(0, after);
    }

    /// <inheritdoc />
    public string Name => "音声クリップの移動";

    /// <inheritdoc />
    public void Execute() => _clip.StartTick = _after;

    /// <inheritdoc />
    public void Undo() => _clip.StartTick = _before;
}

/// <summary>音声クリップを削除する操作（ファイルは消さない）。</summary>
public sealed class RemoveClipCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly AudioClipRegion _clip;
    private int _index;

    /// <summary>作成する。</summary>
    public RemoveClipCommand(SequencerTrack track, AudioClipRegion clip)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _clip = clip ?? throw new ArgumentNullException(nameof(clip));
    }

    /// <inheritdoc />
    public string Name => "音声クリップの削除";

    /// <inheritdoc />
    public void Execute()
    {
        _index = _track.Clips.IndexOf(_clip);
        _track.Clips.Remove(_clip);
    }

    /// <inheritdoc />
    public void Undo() => _track.Clips.Insert(Math.Clamp(_index, 0, _track.Clips.Count), _clip);
}

/// <summary>音声クリップを置く操作（録音した音など）。元に戻すとクリップを外す（ファイルは消さない）。</summary>
public sealed class AddClipCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly AudioClipRegion _clip;

    /// <summary>作成する。</summary>
    /// <param name="track">置く音声トラック</param>
    /// <param name="clip">置くクリップ</param>
    /// <param name="name">操作の名前（元に戻すの表示）</param>
    public AddClipCommand(SequencerTrack track, AudioClipRegion clip, string name = "音声クリップの追加")
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _clip = clip ?? throw new ArgumentNullException(nameof(clip));
        Name = name;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public void Execute() => _track.Clips.Add(_clip);

    /// <inheritdoc />
    public void Undo() => _track.Clips.Remove(_clip);
}
