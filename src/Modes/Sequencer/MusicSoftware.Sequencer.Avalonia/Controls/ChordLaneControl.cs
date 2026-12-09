using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// コードトラック（コード名を並べた帯）。ピアノロールの上に置き、横の位置と拡大率はピアノロールに合わせる（WPF 版と同じ）。
/// クリックでコードを選ぶ（書き換え・削除は上の欄で行う）。
/// </summary>
public sealed class ChordLaneControl : Control
{
    /// <summary>帯の高さ</summary>
    public const double LaneHeight = 24;

    private static readonly IBrush Background = new ImmutableSolidColorBrush(Color.FromRgb(0x2C, 0x2F, 0x36));
    private static readonly IBrush ChordBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x3E, 0x6B, 0x5A));
    private static readonly IBrush SelectedBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xC9, 0x8B, 0x2B));
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE));
    private static readonly IPen EdgePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x1A, 0x1C, 0x20)), 1);
    private static readonly Typeface Font = new(FontFamily.Default);

    private SequencerViewModel? _vm;

    /// <summary>作成する。</summary>
    public ChordLaneControl()
    {
        Height = LaneHeight;
        ClipToBounds = true;
        ToolTip.SetTip(this, "コードトラック：クリックでコードを選ぶ");
    }

    /// <summary>コードが選ばれているか（帯の開始位置が同じなら同じコード）。</summary>
    public static bool IsSelected(ChordRegion region, ChordRegion? selected) =>
        selected is not null && selected.StartTick == region.StartTick;

    /// <summary>帯が見える範囲（0～幅）に一部でも入るか。</summary>
    public static bool IsInView(double x1, double x2, double width) => x2 >= 0 && x1 <= width;

    /// <inheritdoc />
    public override void Render(DrawingContext dc)
    {
        Size size = Bounds.Size;
        dc.DrawRectangle(Background, null, new Rect(size));
        dc.DrawText(Text("コード", 11), new Point(6, 4));
        if (_vm is not { } vm || size.Width <= PianoRollLayout.KeyWidth)
        {
            return;
        }

        PianoRollViewModel roll = vm.PianoRoll;
        double w = size.Width - PianoRollLayout.KeyWidth;
        using (dc.PushClip(new Rect(PianoRollLayout.KeyWidth, 0, w, size.Height)))
        using (dc.PushTransform(Matrix.CreateTranslation(PianoRollLayout.KeyWidth, 0)))
        {
            ChordRegion? selected = vm.Accompaniment.SelectedRegion;
            foreach (ChordRegion region in vm.Accompaniment.Regions)
            {
                double x1 = roll.TickToX(region.StartTick);
                double x2 = roll.TickToX(region.EndTick);
                if (!IsInView(x1, x2, w))
                {
                    continue;
                }

                var rect = new Rect(x1, 2, Math.Max(1, x2 - x1 - 1), Math.Max(0, size.Height - 4));
                dc.DrawRectangle(IsSelected(region, selected) ? SelectedBrush : ChordBrush, EdgePen, rect);
                FormattedText label = Text(region.Name, 12);
                if (label.Width + 6 <= rect.Width)
                {
                    dc.DrawText(label, new Point(Math.Max(x1, 0) + 4, (size.Height - label.Height) / 2));
                }
            }
        }
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is { } old)
        {
            old.PianoRoll.Invalidated -= OnChanged;
            old.Accompaniment.ChordTrackChanged -= OnChanged;
        }

        _vm = DataContext as SequencerViewModel;
        if (_vm is { } vm)
        {
            vm.PianoRoll.Invalidated += OnChanged;
            vm.Accompaniment.ChordTrackChanged += OnChanged;
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Point p = e.GetPosition(this);
        if (_vm is { } vm && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && p.X >= PianoRollLayout.KeyWidth)
        {
            vm.Accompaniment.SelectChordAt((long)vm.PianoRoll.XToTick(p.X - PianoRollLayout.KeyWidth));
            e.Handled = true;
        }
    }

    private static FormattedText Text(string s, double size) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, TextBrush);

    private void OnChanged(object? sender, EventArgs e) => InvalidateVisual();
}
