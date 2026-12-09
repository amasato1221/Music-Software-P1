using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using MusicSoftware.Core.Platform;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// 楽譜・TAB譜を描き、マウス操作を <see cref="ScoreViewModel"/> に渡す（WPF 版と同じ）。
/// 縦スクロールの中に置き、幅は親に合わせる（横幅に入らない小節は次の段へ折り返す）。
/// </summary>
public sealed class ScoreControl : Control
{
    /// <summary>幅が決まっていないときの幅</summary>
    public const double DefaultWidth = 800;

    private ScoreViewModel? _vm;
    private long? _playhead;
    private bool _measuring;

    /// <summary>作成する。</summary>
    public ScoreControl()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    /// <summary>Ctrl の判定に使う OS（Mac は ⌘ を Ctrl とみなす）。テストで切り替える。</summary>
    internal OsKind Os { get; set; } = OsInfo.Current;

    /// <summary>再生位置（描かないなら null）</summary>
    public long? Playhead
    {
        get => _playhead;
        set
        {
            if (_playhead != value)
            {
                _playhead = value;
                InvalidateVisual();
            }
        }
    }

    /// <summary>ティックを含む段の上端と高さ（見つからなければ null）。</summary>
    public (double Top, double Height)? SystemBoundsAt(long tick)
    {
        SystemLayout? system = _vm?.Layout?.Systems.FirstOrDefault(s =>
            s.Measures.Any(m => tick >= m.Measure.StartTick && tick < m.Measure.EndTick));
        return system is null ? null : (system.Top, system.Height);
    }

    /// <summary>マウスの下にあるものの説明（音名と弦・フレット、またはコード名）。何もなければ null。</summary>
    public static string? Describe(ScoreHit hit, FretPosition? position)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (hit.Note is NoteEvent note)
        {
            string text = TabTunings.ToNoteName(note.Note);
            return position is FretPosition p ? $"{text}（{p.StringNumber}弦 {p.Fret}フレット）" : text;
        }

        return hit.Diagram?.ChordName;
    }

    /// <inheritdoc />
    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(Bounds.Size));
        if (_vm?.Layout is not { } layout)
        {
            return;
        }

        ScoreRenderer.Draw(dc, layout, 0, layout.Systems.Count, 0, _vm.Selection, _playhead);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? DefaultWidth : availableSize.Width;
        _measuring = true;
        try
        {
            _vm?.SetWidth(width);
        }
        finally
        {
            _measuring = false;
        }

        return new Size(width, _vm?.Layout?.TotalHeight ?? 0);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.Invalidated -= OnInvalidated;
        }

        _vm = DataContext switch
        {
            SequencerViewModel sequencer => sequencer.Score,
            ScoreViewModel score => score,
            _ => null,
        };
        if (_vm is not null)
        {
            _vm.Invalidated += OnInvalidated;
        }

        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        Point p = e.GetPosition(this);
        _vm.MouseDown(p.X, p.Y, KeyMapping.IsCtrl(e.KeyModifiers, Os));
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            _vm?.MouseUp();
            e.Pointer.Capture(null);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point p = e.GetPosition(this);
        string? tip = _vm?.Layout?.HitTest(p.X, p.Y) is { } hit ? Describe(hit, hit.Note is { } n ? _vm.PositionOf(n) : null) : null;
        ToolTip.SetTip(this, tip);
    }

    private void OnInvalidated(object? sender, EventArgs e)
    {
        if (!_measuring)
        {
            InvalidateMeasure();
        }

        InvalidateVisual();
    }
}
