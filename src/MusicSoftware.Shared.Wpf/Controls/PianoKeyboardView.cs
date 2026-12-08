using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Audio.Music;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>鍵盤のイベント引数</summary>
public sealed class PianoKeyEventArgs : RoutedEventArgs
{
    /// <summary>作成する。</summary>
    public PianoKeyEventArgs(RoutedEvent routedEvent, int note, float velocity)
        : base(routedEvent)
    {
        Note = note;
        Velocity = velocity;
    }

    /// <summary>ノート番号</summary>
    public int Note { get; }

    /// <summary>強さ（0～1。鍵盤の下の方を押すほど強い）</summary>
    public float Velocity { get; }
}

/// <summary>
/// 鍵盤（シンセ・シーケンサーで共用）。マウスで押すと NotePressed、離すと NoteReleased を発生する。
/// PressedNotes に入っているノートは押された色で表示する（PCキーボードや MIDI で押したものの表示用）。
/// </summary>
public sealed class PianoKeyboardView : FrameworkElement
{
    /// <summary>左端のノート番号（C であること）</summary>
    public static readonly DependencyProperty LowestNoteProperty = DependencyProperty.Register(
        nameof(LowestNote), typeof(int), typeof(PianoKeyboardView),
        new FrameworkPropertyMetadata(48, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>表示するオクターブ数</summary>
    public static readonly DependencyProperty OctaveCountProperty = DependencyProperty.Register(
        nameof(OctaveCount), typeof(int), typeof(PianoKeyboardView),
        new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>押された表示にするノート</summary>
    public static readonly DependencyProperty PressedNotesProperty = DependencyProperty.Register(
        nameof(PressedNotes), typeof(IReadOnlyCollection<int>), typeof(PianoKeyboardView),
        new FrameworkPropertyMetadata(Array.Empty<int>(), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>鍵盤が押された</summary>
    public static readonly RoutedEvent NotePressedEvent = EventManager.RegisterRoutedEvent(
        nameof(NotePressed), RoutingStrategy.Bubble, typeof(EventHandler<PianoKeyEventArgs>), typeof(PianoKeyboardView));

    /// <summary>鍵盤が離された</summary>
    public static readonly RoutedEvent NoteReleasedEvent = EventManager.RegisterRoutedEvent(
        nameof(NoteReleased), RoutingStrategy.Bubble, typeof(EventHandler<PianoKeyEventArgs>), typeof(PianoKeyboardView));

    private static readonly Brush PressedBrush = ThemeBrushes.Accent;
    private static readonly Pen KeyPen = new(Brushes.Black, 1);
    private int _mouseNote = -1;

    /// <summary>鍵盤が押された</summary>
    public event EventHandler<PianoKeyEventArgs> NotePressed
    {
        add => AddHandler(NotePressedEvent, value);
        remove => RemoveHandler(NotePressedEvent, value);
    }

    /// <summary>鍵盤が離された</summary>
    public event EventHandler<PianoKeyEventArgs> NoteReleased
    {
        add => AddHandler(NoteReleasedEvent, value);
        remove => RemoveHandler(NoteReleasedEvent, value);
    }

    /// <summary>左端のノート番号</summary>
    public int LowestNote
    {
        get => (int)GetValue(LowestNoteProperty);
        set => SetValue(LowestNoteProperty, value);
    }

    /// <summary>オクターブ数</summary>
    public int OctaveCount
    {
        get => (int)GetValue(OctaveCountProperty);
        set => SetValue(OctaveCountProperty, value);
    }

    /// <summary>押された表示にするノート</summary>
    public IReadOnlyCollection<int> PressedNotes
    {
        get => (IReadOnlyCollection<int>)GetValue(PressedNotesProperty);
        set => SetValue(PressedNotesProperty, value);
    }

    private int HighestNote => LowestNote + OctaveCount * 12;

    private int WhiteKeyCount => OctaveCount * 7 + 1;

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        double whiteWidth = ActualWidth / WhiteKeyCount;
        double height = ActualHeight;
        IReadOnlyCollection<int> pressed = PressedNotes ?? Array.Empty<int>();

        // 白鍵 → 黒鍵の順に描く（黒鍵が上に重なる）
        for (int note = LowestNote; note <= HighestNote; note++)
        {
            if (!NoteUtil.IsBlackKey(note))
            {
                bool on = pressed.Contains(note) || note == _mouseNote;
                dc.DrawRectangle(on ? PressedBrush : Brushes.White, KeyPen, WhiteKeyRect(note, whiteWidth, height));
            }
        }

        for (int note = LowestNote; note <= HighestNote; note++)
        {
            if (NoteUtil.IsBlackKey(note))
            {
                bool on = pressed.Contains(note) || note == _mouseNote;
                dc.DrawRectangle(on ? PressedBrush : Brushes.Black, KeyPen, BlackKeyRect(note, whiteWidth, height));
            }
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        Press(e.GetPosition(this));
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured)
        {
            // ドラッグで鍵盤をなぞる（グリッサンド）
            int note = HitTestNote(e.GetPosition(this));
            if (note != _mouseNote)
            {
                Release();
                Press(e.GetPosition(this));
            }
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Release();
        ReleaseMouseCapture();
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        Release();
    }

    private void Press(Point point)
    {
        int note = HitTestNote(point);
        if (note < 0)
        {
            return;
        }

        _mouseNote = note;
        float velocity = (float)Math.Clamp(0.3 + 0.7 * point.Y / Math.Max(1, ActualHeight), 0.1, 1.0);
        RaiseEvent(new PianoKeyEventArgs(NotePressedEvent, note, velocity));
        InvalidateVisual();
    }

    private void Release()
    {
        if (_mouseNote < 0)
        {
            return;
        }

        int note = _mouseNote;
        _mouseNote = -1;
        RaiseEvent(new PianoKeyEventArgs(NoteReleasedEvent, note, 0));
        InvalidateVisual();
    }

    private int HitTestNote(Point point)
    {
        double whiteWidth = ActualWidth / WhiteKeyCount;
        for (int note = LowestNote; note <= HighestNote; note++)
        {
            if (NoteUtil.IsBlackKey(note) && BlackKeyRect(note, whiteWidth, ActualHeight).Contains(point))
            {
                return note;
            }
        }

        for (int note = LowestNote; note <= HighestNote; note++)
        {
            if (!NoteUtil.IsBlackKey(note) && WhiteKeyRect(note, whiteWidth, ActualHeight).Contains(point))
            {
                return note;
            }
        }

        return -1;
    }

    private Rect WhiteKeyRect(int note, double whiteWidth, double height) =>
        new(NoteUtil.WhiteKeyIndex(note, LowestNote) * whiteWidth, 0, whiteWidth, height);

    private Rect BlackKeyRect(int note, double whiteWidth, double height)
    {
        double width = whiteWidth * 0.6;
        double x = (NoteUtil.WhiteKeyIndex(note, LowestNote) + 1) * whiteWidth - width / 2;
        return new Rect(x, 0, width, height * 0.62);
    }
}
