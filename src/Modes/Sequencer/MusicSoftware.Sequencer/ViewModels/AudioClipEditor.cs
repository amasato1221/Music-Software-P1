using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// 音声トラックの打ち込み欄（波形の表示）でのクリップの選択・移動・削除。
/// 時間軸（表示位置・拡大率・グリッド）はピアノロールと共通にする。
/// 移動・削除は元に戻せる（<see cref="SequencerDocument.History"/> に積む）。
/// </summary>
public sealed class AudioClipEditor
{
    private readonly SequencerDocument _doc;
    private readonly PianoRollViewModel _roll;
    private AudioClipRegion? _selected;
    private AudioClipRegion? _dragging;
    private double _dragOriginTick;
    private long _dragPreviewTick;

    /// <summary>作成する。</summary>
    /// <param name="document">編集中のデータ</param>
    /// <param name="roll">時間軸を共有するピアノロール</param>
    public AudioClipEditor(SequencerDocument document, PianoRollViewModel roll)
    {
        _doc = document ?? throw new ArgumentNullException(nameof(document));
        _roll = roll ?? throw new ArgumentNullException(nameof(roll));
        _doc.SelectedTrackChanged += (_, _) => Reset();
        _doc.ProjectReplaced += (_, _) => Reset();
    }

    /// <summary>表示を描き直す必要がある</summary>
    public event EventHandler? Invalidated;

    /// <summary>選択中のトラックが音声トラックならそのトラック（それ以外は null）</summary>
    public SequencerTrack? Track => _doc.SelectedTrack is { IsAudio: true } track ? track : null;

    /// <summary>選択中のクリップ（削除・元に戻すで消えたら null）</summary>
    public AudioClipRegion? Selected
    {
        get
        {
            if (_selected is null || Track is not { } track)
            {
                return null;
            }

            return track.Clips.Contains(_selected) ? _selected : null;
        }
    }

    /// <summary>ドラッグ中か</summary>
    public bool IsDragging => _dragging is not null;

    /// <summary>
    /// 表示する開始位置。ドラッグ中のクリップはドラッグ先（グリッドに合わせた位置）、それ以外は保存されている位置。
    /// </summary>
    public long DisplayStartTick(AudioClipRegion clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return ReferenceEquals(clip, _dragging) ? _dragPreviewTick : clip.StartTick;
    }

    /// <summary>表示する終わりの位置（ドラッグ中はドラッグ先からの長さ）。</summary>
    public long DisplayEndTick(AudioClipRegion clip) =>
        DisplayStartTick(clip) + (_doc.Project.ClipEndTick(clip) - clip.StartTick);

    /// <summary>
    /// 画面の x（時間軸の左端から）にあるクリップ。重なっていたら後に置いた（上に描く）ものを返す。なければ null。
    /// </summary>
    public AudioClipRegion? HitTest(double x)
    {
        if (Track is not { } track)
        {
            return null;
        }

        double tick = _roll.XToTick(x);
        for (int i = track.Clips.Count - 1; i >= 0; i--)
        {
            AudioClipRegion clip = track.Clips[i];
            if (tick >= DisplayStartTick(clip) && tick < DisplayEndTick(clip))
            {
                return clip;
            }
        }

        return null;
    }

    /// <summary>押した。クリップの上なら選んでドラッグを始め、何もないところなら選択を外す。</summary>
    /// <returns>クリップを押したら true</returns>
    public bool MouseDown(double x)
    {
        _dragging = null;
        AudioClipRegion? hit = HitTest(x);
        _selected = hit;
        if (hit is not null)
        {
            _dragging = hit;
            _dragOriginTick = _roll.XToTick(x);
            _dragPreviewTick = hit.StartTick;
        }

        Invalidate();
        return hit is not null;
    }

    /// <summary>ドラッグ中なら、動かした量をグリッドに合わせてドラッグ先を決める（0より前には行かない）。</summary>
    public void MouseMove(double x)
    {
        if (_dragging is not { } clip)
        {
            return;
        }

        long moved = clip.StartTick + (long)Math.Round(_roll.XToTick(x) - _dragOriginTick);
        long snapped = Math.Max(0, Quantizer.Round(moved, _roll.GridTicks));
        if (snapped != _dragPreviewTick)
        {
            _dragPreviewTick = snapped;
            Invalidate();
        }
    }

    /// <summary>離した。位置が変わっていれば移動を確定する（元に戻せる）。</summary>
    /// <returns>移動したら true</returns>
    public bool MouseUp()
    {
        if (_dragging is not { } clip)
        {
            return false;
        }

        _dragging = null;
        bool moved = _dragPreviewTick != clip.StartTick && Track?.Clips.Contains(clip) == true;
        if (moved)
        {
            _doc.History.Execute(new MoveClipCommand(clip, clip.StartTick, _dragPreviewTick));
        }

        Invalidate();
        return moved;
    }

    /// <summary>ドラッグをやめる（位置は変えない）。</summary>
    public void CancelDrag()
    {
        if (_dragging is not null)
        {
            _dragging = null;
            Invalidate();
        }
    }

    /// <summary>選択中のクリップを削除する（元に戻せる。ファイルは消さない）。</summary>
    /// <returns>削除したら true</returns>
    public bool DeleteSelected()
    {
        if (Track is not { } track || Selected is not { } clip)
        {
            return false;
        }

        CancelDrag();
        _doc.History.Execute(new RemoveClipCommand(track, clip));
        _selected = null;
        Invalidate();
        return true;
    }

    /// <summary>選択を外す。</summary>
    public void ClearSelection()
    {
        _selected = null;
        Invalidate();
    }

    /// <summary>描き直しを知らせる。</summary>
    public void Invalidate() => Invalidated?.Invoke(this, EventArgs.Empty);

    private void Reset()
    {
        _selected = null;
        _dragging = null;
        Invalidate();
    }
}
