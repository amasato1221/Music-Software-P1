using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MusicSoftware.Player.Chords;

namespace MusicSoftware.Player.Views.Controls;

/// <summary>コードの帯（時間に沿ってコード名を並べる）と再生位置を描く。</summary>
public sealed class ChordLaneView : FrameworkElement
{
    /// <summary>区間</summary>
    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(IReadOnlyList<ChordLaneItem>), typeof(ChordLaneView),
        new FrameworkPropertyMetadata(Array.Empty<ChordLaneItem>(), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>再生位置（0～1）</summary>
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(ChordLaneView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush[] Fills =
    [
        new SolidColorBrush(Color.FromRgb(0x2B, 0x3A, 0x4F)),
        new SolidColorBrush(Color.FromRgb(0x33, 0x47, 0x5F)),
    ];

    private static readonly Brush Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x1F, 0x26));
    private static readonly Pen CursorPen = new(Brushes.White, 1.5);
    private static readonly Typeface Font = new("Segoe UI");

    /// <summary>区間</summary>
    public IReadOnlyList<ChordLaneItem> Items
    {
        get => (IReadOnlyList<ChordLaneItem>)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>再生位置（0～1）</summary>
    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRectangle(Background, null, area);
        IReadOnlyList<ChordLaneItem> items = Items ?? Array.Empty<ChordLaneItem>();
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        for (int i = 0; i < items.Count; i++)
        {
            ChordLaneItem item = items[i];
            double x = item.StartRatio * area.Width;
            double w = Math.Max(1, (item.EndRatio - item.StartRatio) * area.Width);
            dc.DrawRectangle(Fills[i % 2], null, new Rect(x, 0, w, area.Height));

            var text = new FormattedText(item.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 12, Brushes.White, dpi);
            if (text.Width + 4 <= w)
            {
                dc.DrawText(text, new Point(x + 2, (area.Height - text.Height) / 2));
            }
        }

        double cursorX = Math.Clamp(Progress, 0, 1) * area.Width;
        dc.DrawLine(CursorPen, new Point(cursorX, 0), new Point(cursorX, area.Height));
    }
}
