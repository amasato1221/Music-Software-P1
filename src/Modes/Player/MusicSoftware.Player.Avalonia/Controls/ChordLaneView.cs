using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Player.Chords;

namespace MusicSoftware.Player.Avalonia.Controls;

/// <summary>コードの帯（時間に沿ってコード名を並べる）と再生位置を描く（WPF 版と同じ見た目）。</summary>
public sealed class ChordLaneView : Control
{
    /// <summary>区間</summary>
    public static readonly StyledProperty<IReadOnlyList<ChordLaneItem>?> ItemsProperty =
        AvaloniaProperty.Register<ChordLaneView, IReadOnlyList<ChordLaneItem>?>(nameof(Items), Array.Empty<ChordLaneItem>());

    /// <summary>再生位置（0～1）</summary>
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<ChordLaneView, double>(nameof(Progress));

    /// <summary>文字の大きさ</summary>
    public const double FontSize = 12;

    private static readonly IBrush[] Fills =
    [
        new ImmutableSolidColorBrush(Color.FromRgb(0x2B, 0x3A, 0x4F)),
        new ImmutableSolidColorBrush(Color.FromRgb(0x33, 0x47, 0x5F)),
    ];

    private static readonly IBrush LaneBackground = new ImmutableSolidColorBrush(Color.FromRgb(0x1A, 0x1F, 0x26));
    private static readonly IPen CursorPen = new ImmutablePen(Brushes.White, 1.5);

    static ChordLaneView()
    {
        AffectsRender<ChordLaneView>(ItemsProperty, ProgressProperty);
    }

    /// <summary>区間</summary>
    public IReadOnlyList<ChordLaneItem>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>再生位置（0～1）</summary>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>区間の四角（横は割合×幅、幅は最低 1）</summary>
    public static Rect ItemRect(ChordLaneItem item, Size area) =>
        new(item.StartRatio * area.Width, 0, Math.Max(1, (item.EndRatio - item.StartRatio) * area.Width), area.Height);

    /// <summary>コード名を区間に書くか（左右に 2 ずつ余白を取って収まるときだけ書く）</summary>
    public static bool FitsText(double textWidth, double itemWidth) => textWidth + 4 <= itemWidth;

    /// <summary>再生位置の線の横位置（0～1 に収める）</summary>
    public static double CursorX(double progress, double width) => Math.Clamp(progress, 0, 1) * width;

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.DrawRectangle(LaneBackground, null, area);
        IReadOnlyList<ChordLaneItem> items = Items ?? Array.Empty<ChordLaneItem>();

        for (int i = 0; i < items.Count; i++)
        {
            Rect rect = ItemRect(items[i], area.Size);
            context.DrawRectangle(Fills[i % 2], null, rect);

            var text = new FormattedText(items[i].Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                Typeface.Default, FontSize, Brushes.White);
            if (FitsText(text.Width, rect.Width))
            {
                context.DrawText(text, new Point(rect.X + 2, (area.Height - text.Height) / 2));
            }
        }

        double cursorX = CursorX(Progress, area.Width);
        context.DrawLine(CursorPen, new Point(cursorX, 0), new Point(cursorX, area.Height));
    }
}
