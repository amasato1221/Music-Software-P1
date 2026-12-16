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

/// <summary>音声クリップの位置・使う範囲・フェード・音量を変える操作（端の伸縮・フェード・音量で共通）。</summary>
public sealed class ChangeClipCommand : IEditCommand
{
    private readonly AudioClipRegion _clip;
    private readonly AudioClipState _before;
    private readonly AudioClipState _after;

    /// <summary>作成する。</summary>
    /// <param name="clip">変えるクリップ</param>
    /// <param name="before">変える前の値</param>
    /// <param name="after">変えた後の値</param>
    /// <param name="name">履歴に出す名前</param>
    public ChangeClipCommand(AudioClipRegion clip, AudioClipState before, AudioClipState after, string name)
    {
        _clip = clip ?? throw new ArgumentNullException(nameof(clip));
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _before = before;
        _after = after;
        Name = name;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public void Execute() => _clip.State = _after;

    /// <inheritdoc />
    public void Undo() => _clip.State = _before;
}

/// <summary>
/// 音声クリップを2つに分ける操作。前半は元のクリップを縮め（フェードアウトなし）、
/// 後半は新しいクリップ（フェードインなし、元のフェードアウトを引き継ぐ）を元のクリップのすぐ後ろに入れる。
/// </summary>
public sealed class SplitClipCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly AudioClipRegion _clip;
    private readonly AudioClipState _before;
    private readonly AudioClipState _left;

    /// <summary>作成する。</summary>
    /// <param name="track">クリップのあるトラック</param>
    /// <param name="clip">分けるクリップ</param>
    /// <param name="splitTick">分ける位置（ティック、クリップの中）</param>
    /// <param name="splitSeconds">クリップの頭から分ける位置までの秒（0 より大きく、使う長さより短い）</param>
    public SplitClipCommand(SequencerTrack track, AudioClipRegion clip, long splitTick, double splitSeconds)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _clip = clip ?? throw new ArgumentNullException(nameof(clip));
        if (!(splitSeconds > 0 && splitSeconds < clip.DurationSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(splitSeconds));
        }

        _before = clip.State;
        _left = _before with
        {
            DurationSeconds = splitSeconds,
            FadeInSeconds = Math.Min(_before.FadeInSeconds, splitSeconds),
            FadeOutSeconds = 0,
        };
        double rest = _before.DurationSeconds - splitSeconds;
        Right = new AudioClipRegion(clip.FilePath, splitTick, rest, clip.Name)
        {
            State = _before with
            {
                StartTick = splitTick,
                OffsetSeconds = _before.OffsetSeconds + splitSeconds,
                DurationSeconds = rest,
                FadeInSeconds = 0,
                FadeOutSeconds = Math.Min(_before.FadeOutSeconds, rest),
            },

            // 元のテンポと「曲のテンポに合わせる」は後半にも引き継ぐ（Issue #166）
            SourceTempo = clip.SourceTempo,
            FollowTempo = clip.FollowTempo,
        };
    }

    /// <summary>後半のクリップ</summary>
    public AudioClipRegion Right { get; }

    /// <inheritdoc />
    public string Name => "音声クリップの分割";

    /// <inheritdoc />
    public void Execute()
    {
        _clip.State = _left;
        int index = _track.Clips.IndexOf(_clip);
        _track.Clips.Insert(index < 0 ? _track.Clips.Count : index + 1, Right);
    }

    /// <inheritdoc />
    public void Undo()
    {
        _track.Clips.Remove(Right);
        _clip.State = _before;
    }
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
