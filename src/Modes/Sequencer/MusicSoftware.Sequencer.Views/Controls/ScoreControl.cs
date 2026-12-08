using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>
/// 楽譜・TAB譜を描き、マウス操作を <see cref="ScoreViewModel"/> に渡す。
/// 縦スクロールの中に置き、幅は親に合わせる（横幅に入らない小節は次の段へ折り返す）。
/// </summary>
public sealed class ScoreControl : FrameworkElement
{
    private ScoreViewModel? _vm;
    private long? _playhead;
    private bool _measuring;

    /// <summary>作成する。</summary>
    public ScoreControl()
    {
        Focusable = true;
        ClipToBounds = true;
        DataContextChanged += (_, e) =>
        {
            if (_vm is not null)
            {
                _vm.Invalidated -= OnInvalidated;
            }

            _vm = e.NewValue switch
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
        };
    }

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

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width;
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
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize));
        if (_vm?.Layout is not { } layout)
        {
            return;
        }

        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        ScoreRenderer.Draw(dc, layout, 0, layout.Systems.Count, 0, _vm.Selection, _playhead, dip);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_vm is null)
        {
            return;
        }

        Focus();
        Point p = e.GetPosition(this);
        _vm.MouseDown(p.X, p.Y, (Keyboard.Modifiers & ModifierKeys.Control) != 0);
        CaptureMouse();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _vm?.MouseUp();
        ReleaseMouseCapture();
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_vm?.Layout?.HitTest(e.GetPosition(this).X, e.GetPosition(this).Y) is { } hit)
        {
            ToolTip = Describe(hit);
        }
        else
        {
            ToolTip = null;
        }
    }

    private string? Describe(ScoreHit hit)
    {
        if (hit.Note is NoteEvent note)
        {
            string text = TabTunings.ToNoteName(note.Note);
            return _vm?.PositionOf(note) is FretPosition p ? $"{text}（{p.StringNumber}弦 {p.Fret}フレット）" : text;
        }

        return hit.Diagram?.ChordName;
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
