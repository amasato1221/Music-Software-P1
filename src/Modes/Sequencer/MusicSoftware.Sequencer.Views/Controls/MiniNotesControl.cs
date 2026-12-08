using System.Windows;
using System.Windows.Media;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>ステップ入力の画面で、ステップ入力でないトラックのノートを小さく描く。</summary>
public sealed class MiniNotesControl : FrameworkElement
{
    /// <summary>描くノート</summary>
    public static readonly DependencyProperty NotesProperty = DependencyProperty.Register(
        nameof(Notes), typeof(IReadOnlyList<MiniNote>), typeof(MiniNotesControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Background = Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xF2)));
    private static readonly Brush NoteBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x4A, 0x7B, 0xC8)));

    /// <summary>描くノート</summary>
    public IReadOnlyList<MiniNote>? Notes
    {
        get => (IReadOnlyList<MiniNote>?)GetValue(NotesProperty);
        set => SetValue(NotesProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        dc.DrawRectangle(Background, null, new Rect(0, 0, w, h));
        if (Notes is not { Count: > 0 } notes || w <= 0 || h <= 4)
        {
            return;
        }

        const double noteHeight = 3;
        double usable = h - noteHeight - 2;
        foreach (MiniNote note in notes)
        {
            double x = note.X * w;
            double width = Math.Max(2, note.Width * w);
            dc.DrawRectangle(NoteBrush, null, new Rect(x, 1 + (note.Y * usable), width, noteHeight));
        }
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
