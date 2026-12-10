using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>ステップ入力の画面で、ステップ入力でないトラックのノートを小さく描く（WPF 版と同じ）。</summary>
public sealed class MiniNotesControl : Control
{
    /// <summary>描くノート</summary>
    public static readonly StyledProperty<IReadOnlyList<MiniNote>?> NotesProperty =
        AvaloniaProperty.Register<MiniNotesControl, IReadOnlyList<MiniNote>?>(nameof(Notes));

    /// <summary>ノートの棒の高さ</summary>
    public const double NoteHeight = 3;

    static MiniNotesControl()
    {
        AffectsRender<MiniNotesControl>(NotesProperty);
    }

    /// <summary>描くノート</summary>
    public IReadOnlyList<MiniNote>? Notes
    {
        get => GetValue(NotesProperty);
        set => SetValue(NotesProperty, value);
    }

    /// <summary>
    /// ノートの四角（割合の位置を大きさに合わせる）。ノートがない・幅がない・高さが 4 以下なら描かない。幅は最低 2。
    /// </summary>
    public static IReadOnlyList<Rect> NoteRects(IReadOnlyList<MiniNote>? notes, Size size)
    {
        if (notes is not { Count: > 0 } || size.Width <= 0 || size.Height <= 4)
        {
            return Array.Empty<Rect>();
        }

        double usable = size.Height - NoteHeight - 2;
        return notes.Select(n => new Rect(n.X * size.Width, 1 + (n.Y * usable), Math.Max(2, n.Width * size.Width), NoteHeight)).ToList();
    }

    /// <inheritdoc />
    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(ThemeBrushes.Input, null, new Rect(Bounds.Size));
        foreach (Rect rect in NoteRects(Notes, Bounds.Size))
        {
            dc.DrawRectangle(ThemeBrushes.Accent, null, rect);
        }
    }
}
