using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>
/// コードトラック（コード名を並べた帯）。ピアノロールの上に置き、横の位置と拡大率はピアノロールに合わせる。
/// クリックでコードを選ぶ（書き換え・削除は上の欄で行う）。
/// </summary>
public sealed class ChordLaneControl : FrameworkElement
{
    /// <summary>帯の高さ</summary>
    public const double LaneHeight = 24;

    private static readonly Brush Background = Frozen(new SolidColorBrush(Color.FromRgb(0x2C, 0x2F, 0x36)));
    private static readonly Brush ChordBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x3E, 0x6B, 0x5A)));
    private static readonly Brush SelectedBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xC9, 0x8B, 0x2B)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)));
    private static readonly Pen EdgePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x1A, 0x1C, 0x20)), 1));
    private static readonly Typeface Font = new("Yu Gothic UI");

    private SequencerViewModel? _vm;

    /// <summary>作成する。</summary>
    public ChordLaneControl()
    {
        Height = LaneHeight;
        ClipToBounds = true;
        ToolTip = "コードトラック：クリックでコードを選ぶ";
        DataContextChanged += (_, e) => Attach(e.NewValue as SequencerViewModel);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
        dc.DrawText(Text("コード", 11), new Point(6, 4));
        if (_vm is not { } vm || ActualWidth <= PianoRollControl.KeyWidth)
        {
            return;
        }

        PianoRollViewModel roll = vm.PianoRoll;
        double w = ActualWidth - PianoRollControl.KeyWidth;
        dc.PushClip(new RectangleGeometry(new Rect(PianoRollControl.KeyWidth, 0, w, ActualHeight)));
        dc.PushTransform(new TranslateTransform(PianoRollControl.KeyWidth, 0));
        ChordRegion? selected = vm.Accompaniment.SelectedRegion;
        foreach (ChordRegion region in vm.Accompaniment.Regions)
        {
            double x1 = roll.TickToX(region.StartTick);
            double x2 = roll.TickToX(region.EndTick);
            if (x2 < 0 || x1 > w)
            {
                continue;
            }

            bool isSelected = selected is not null && selected.StartTick == region.StartTick;
            var rect = new Rect(x1, 2, Math.Max(1, x2 - x1 - 1), ActualHeight - 4);
            dc.DrawRectangle(isSelected ? SelectedBrush : ChordBrush, EdgePen, rect);
            FormattedText label = Text(region.Name, 12);
            if (label.Width + 6 <= rect.Width)
            {
                dc.DrawText(label, new Point(Math.Max(x1, 0) + 4, (ActualHeight - label.Height) / 2));
            }
        }

        dc.Pop();
        dc.Pop();
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Point p = e.GetPosition(this);
        if (_vm is { } vm && p.X >= PianoRollControl.KeyWidth)
        {
            vm.Accompaniment.SelectChordAt((long)vm.PianoRoll.XToTick(p.X - PianoRollControl.KeyWidth));
            e.Handled = true;
        }
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private void Attach(SequencerViewModel? vm)
    {
        if (_vm is { } old)
        {
            old.PianoRoll.Invalidated -= OnChanged;
            old.Accompaniment.ChordTrackChanged -= OnChanged;
        }

        _vm = vm;
        if (vm is not null)
        {
            vm.PianoRoll.Invalidated += OnChanged;
            vm.Accompaniment.ChordTrackChanged += OnChanged;
        }

        InvalidateVisual();
    }

    private void OnChanged(object? sender, EventArgs e) => InvalidateVisual();

    private FormattedText Text(string s, double size) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
