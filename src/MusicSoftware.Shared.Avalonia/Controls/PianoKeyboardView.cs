using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using MusicSoftware.Audio.Music;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Controls;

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
/// 鍵盤（シンセ・シーケンサーで共用、WPF 版と同じ）。マウスで押すと NotePressed、離すと NoteReleased を発生する。
/// PressedNotes に入っているノートは押された色で表示する（PCキーボードや MIDI で押したものの表示用）。
/// </summary>
public sealed class PianoKeyboardView : Control
{
    /// <summary>左端のノート番号（C であること）</summary>
    public static readonly StyledProperty<int> LowestNoteProperty =
        AvaloniaProperty.Register<PianoKeyboardView, int>(nameof(LowestNote), 48);

    /// <summary>表示するオクターブ数</summary>
    public static readonly StyledProperty<int> OctaveCountProperty =
        AvaloniaProperty.Register<PianoKeyboardView, int>(nameof(OctaveCount), 3);

    /// <summary>押された表示にするノート</summary>
    public static readonly StyledProperty<IReadOnlyCollection<int>?> PressedNotesProperty =
        AvaloniaProperty.Register<PianoKeyboardView, IReadOnlyCollection<int>?>(nameof(PressedNotes), Array.Empty<int>());

    /// <summary>鍵盤が押された</summary>
    public static readonly RoutedEvent<PianoKeyEventArgs> NotePressedEvent =
        RoutedEvent.Register<PianoKeyboardView, PianoKeyEventArgs>(nameof(NotePressed), RoutingStrategies.Bubble);

    /// <summary>鍵盤が離された</summary>
    public static readonly RoutedEvent<PianoKeyEventArgs> NoteReleasedEvent =
        RoutedEvent.Register<PianoKeyboardView, PianoKeyEventArgs>(nameof(NoteReleased), RoutingStrategies.Bubble);

    private static readonly IPen KeyPen = new Pen(Brushes.Black, 1).ToImmutable();
    private int _mouseNote = -1;
    private bool _pressing;

    static PianoKeyboardView()
    {
        AffectsRender<PianoKeyboardView>(LowestNoteProperty, OctaveCountProperty, PressedNotesProperty);
    }

    /// <summary>鍵盤が押された</summary>
    public event EventHandler<PianoKeyEventArgs>? NotePressed
    {
        add => AddHandler(NotePressedEvent, value);
        remove => RemoveHandler(NotePressedEvent, value);
    }

    /// <summary>鍵盤が離された</summary>
    public event EventHandler<PianoKeyEventArgs>? NoteReleased
    {
        add => AddHandler(NoteReleasedEvent, value);
        remove => RemoveHandler(NoteReleasedEvent, value);
    }

    /// <summary>左端のノート番号</summary>
    public int LowestNote
    {
        get => GetValue(LowestNoteProperty);
        set => SetValue(LowestNoteProperty, value);
    }

    /// <summary>オクターブ数</summary>
    public int OctaveCount
    {
        get => GetValue(OctaveCountProperty);
        set => SetValue(OctaveCountProperty, value);
    }

    /// <summary>押された表示にするノート</summary>
    public IReadOnlyCollection<int>? PressedNotes
    {
        get => GetValue(PressedNotesProperty);
        set => SetValue(PressedNotesProperty, value);
    }

    /// <summary>マウスで押している鍵盤（押していなければ -1）</summary>
    public int MouseNote => _mouseNote;

    private int HighestNote => LowestNote + OctaveCount * 12;

    private int WhiteKeyCount => OctaveCount * 7 + 1;

    /// <summary>押した高さから強さを求める（上端 0.3、下端 1.0、範囲外は 0.1～1.0 に収める）。</summary>
    public static float VelocityAt(double y, double height) =>
        (float)Math.Clamp(0.3 + 0.7 * y / Math.Max(1, height), 0.1, 1.0);

    /// <summary>位置にある鍵盤のノート番号。黒鍵を先に調べる（白鍵の上に重なるため）。鍵盤の外なら -1。</summary>
    public int HitTestNote(Point point)
    {
        double whiteWidth = Bounds.Width / WhiteKeyCount;
        for (int note = LowestNote; note <= HighestNote; note++)
        {
            if (NoteUtil.IsBlackKey(note) && BlackKeyRect(note, whiteWidth, Bounds.Height).Contains(point))
            {
                return note;
            }
        }

        for (int note = LowestNote; note <= HighestNote; note++)
        {
            if (!NoteUtil.IsBlackKey(note) && WhiteKeyRect(note, whiteWidth, Bounds.Height).Contains(point))
            {
                return note;
            }
        }

        return -1;
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        double whiteWidth = Bounds.Width / WhiteKeyCount;
        double height = Bounds.Height;
        IReadOnlyCollection<int> pressed = PressedNotes ?? Array.Empty<int>();

        // 白鍵 → 黒鍵の順に描く（黒鍵が上に重なる）
        for (int note = LowestNote; note <= HighestNote; note++)
        {
            if (!NoteUtil.IsBlackKey(note))
            {
                bool on = pressed.Contains(note) || note == _mouseNote;
                context.DrawRectangle(on ? ThemeBrushes.Accent : Brushes.White, KeyPen, WhiteKeyRect(note, whiteWidth, height));
            }
        }

        for (int note = LowestNote; note <= HighestNote; note++)
        {
            if (NoteUtil.IsBlackKey(note))
            {
                bool on = pressed.Contains(note) || note == _mouseNote;
                context.DrawRectangle(on ? ThemeBrushes.Accent : Brushes.Black, KeyPen, BlackKeyRect(note, whiteWidth, height));
            }
        }
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _pressing = true;
        e.Pointer.Capture(this);
        Press(e.GetPosition(this));
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_pressing)
        {
            return;
        }

        // ドラッグで鍵盤をなぞる（グリッサンド）
        Point point = e.GetPosition(this);
        if (HitTestNote(point) != _mouseNote)
        {
            Release();
            Press(point);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressing = false;
        Release();
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressing = false;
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
        RaiseEvent(new PianoKeyEventArgs(NotePressedEvent, note, VelocityAt(point.Y, Bounds.Height)));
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

    private Rect WhiteKeyRect(int note, double whiteWidth, double height) =>
        new(NoteUtil.WhiteKeyIndex(note, LowestNote) * whiteWidth, 0, whiteWidth, height);

    private Rect BlackKeyRect(int note, double whiteWidth, double height)
    {
        double width = whiteWidth * 0.6;
        double x = (NoteUtil.WhiteKeyIndex(note, LowestNote) + 1) * whiteWidth - width / 2;
        return new Rect(x, 0, width, height * 0.62);
    }
}
