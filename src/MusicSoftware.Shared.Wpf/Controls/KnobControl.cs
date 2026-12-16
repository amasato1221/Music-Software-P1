using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Wpf.Automation;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// つまみ。上下ドラッグまたはホイールで値を変える（Shift で細かく）。ダブルクリックで既定値に戻す。
/// フォーカス中は ↑↓←→（Shift で細かく）・PageUp/PageDown・Home（既定値）でも動かせ、輪の外側に枠を出す。
/// IsValueInputEnabled が true なら Enter・F2 で数値の入力欄を出す（Enter で確定、Esc で取り消し、ほかを押すと確定）。
/// Minimum・Maximum・Value・SmallChange は RangeBase のものを使う。
/// </summary>
public sealed class KnobControl : RangeBase
{
    /// <summary>既定値（ダブルクリックで戻る値）</summary>
    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(double), typeof(KnobControl), new PropertyMetadata(0.0));

    /// <summary>数値の入力欄を使えるか（値と表示の単位が同じエフェクトのつまみだけで使う）</summary>
    public static readonly DependencyProperty IsValueInputEnabledProperty = DependencyProperty.Register(
        nameof(IsValueInputEnabled), typeof(bool), typeof(KnobControl), new PropertyMetadata(false));

    private const double StartAngle = -135;
    private const double SweepAngle = 270;
    private const double PixelsForFullRange = 200;
    private Point _dragStart;
    private double _valueAtDragStart;
    private Popup? _inputPopup;
    private TextBox? _inputBox;
    private bool _editing;

    /// <summary>標準のフォーカスの枠を出さないための、中身のない Style</summary>
    internal static readonly Style NoFocusVisualStyle = CreateNoFocusVisualStyle();

    /// <summary>指定がないときの大きさ（幅・高さ）</summary>
    public const double DefaultSize = 48;

    /// <summary>指定がないときの最大値</summary>
    public const double DefaultMaximum = 1;

    /// <summary>指定がないときのホイール1回の量（範囲に対する割合）</summary>
    public const double DefaultSmallChange = 0.01;

    static KnobControl()
    {
        FocusableProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(true));

        // フォーカスの枠は OnRender で輪の外側に描く（標準の点線の四角は出さない）
        // （既定値に null を指定しても FrameworkElement の既定の枠が引き継がれるため、中身のない Style を既定値にする）
        FocusVisualStyleProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(NoFocusVisualStyle));

        // 初期値は「既定値」として持つ。コンストラクターで直接代入（ローカル値）すると、
        // DataTemplate の中で指定した Maximum="{Binding Max}" や Width、スタイルの Setter より優先されてしまい、
        // 最大が常に 1 になる不具合があった（ローカル値はテンプレート・スタイルより強いため）。
        MaximumProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(DefaultMaximum));
        SmallChangeProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(DefaultSmallChange));
        WidthProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(DefaultSize, FrameworkPropertyMetadataOptions.AffectsMeasure));
        HeightProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(DefaultSize, FrameworkPropertyMetadataOptions.AffectsMeasure));
    }

    /// <summary>既定値</summary>
    public double DefaultValue
    {
        get => (double)GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    /// <summary>読み上げソフト用（名前と値を読めるスライダーとして見せる。Issue #126）</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new KnobAutomationPeer(this);

    /// <summary>数値の入力欄を使えるか</summary>
    public bool IsValueInputEnabled
    {
        get => (bool)GetValue(IsValueInputEnabledProperty);
        set => SetValue(IsValueInputEnabledProperty, value);
    }

    /// <summary>数値の入力欄を出しているか</summary>
    public bool IsEditing => _editing;

    /// <summary>数値の入力欄（一度も出していないときは null）</summary>
    public TextBox? InputBox => _inputBox;

    /// <summary>このキーをつまみで扱うか（メイン画面のショートカットより優先させるかの判定に使う）。</summary>
    public bool HandlesKey(Key key, ModifierKeys modifiers) => ToKnobKey(key, modifiers) != KnobKey.None;

    /// <summary>キー操作を行う。扱ったら true。</summary>
    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        KnobKey action = ToKnobKey(key, modifiers);
        if (action == KnobKey.None)
        {
            return false;
        }

        if (action == KnobKey.BeginInput)
        {
            BeginValueInput();
            return true;
        }

        Value = KnobInput.ValueForKey(action, modifiers.HasFlag(ModifierKeys.Shift), Value, Minimum, Maximum, SmallChange, DefaultValue);
        return true;
    }

    /// <summary>数値の入力欄を出す（使えないとき・出しているときは何もしない）。</summary>
    public void BeginValueInput()
    {
        if (!IsValueInputEnabled || IsEditing)
        {
            return;
        }

        // 入力欄は最初に使うときに作り、以後は使い回す（欄と Popup は必ず一緒に作る）
        if (_inputBox is null)
        {
            _inputBox = new TextBox
            {
                MinWidth = Math.Max(ActualWidth, 56),
                Background = ThemeBrushes.Input,
                Foreground = ThemeBrushes.Text,
                CaretBrush = ThemeBrushes.Text,
                BorderBrush = ThemeBrushes.Accent,
                TextAlignment = TextAlignment.Center,
                ToolTip = "数値を入力して Enter（Esc で取り消し）",
            };
            _inputBox.KeyDown += OnInputBoxKeyDown;
            _inputBox.LostKeyboardFocus += (_, _) => CommitValueInput(refocus: false);
            _inputPopup = new Popup
            {
                Child = _inputBox,
                PlacementTarget = this,
                Placement = PlacementMode.Center,
                StaysOpen = false,
            };

            // 欄の外をクリックして閉じたときも確定する（Enter・Esc で閉じたときは先に _editing が false になっている）
            _inputPopup.Closed += (_, _) => CommitValueInput(refocus: false);
        }

        _inputBox.Text = KnobInput.Format(Value);
        _editing = true;
        _inputPopup!.IsOpen = true;
        _inputBox.Focus();
        _inputBox.SelectAll();
    }

    /// <summary>入力欄の数値で確定して閉じる。読めない文字なら値は変えない。値を変えたら true。</summary>
    public bool CommitValueInput(bool refocus = true)
    {
        if (!IsEditing)
        {
            return false;
        }

        bool parsed = KnobInput.TryParse(_inputBox!.Text, Minimum, Maximum, out double value);
        CloseValueInput(refocus);
        if (parsed)
        {
            Value = value;
        }

        return parsed;
    }

    /// <summary>入力欄を取り消して閉じる。</summary>
    public void CancelValueInput()
    {
        if (IsEditing)
        {
            CloseValueInput(refocus: true);
        }
    }

    private void CloseValueInput(bool refocus)
    {
        _editing = false;
        _inputPopup!.IsOpen = false;
        if (refocus)
        {
            Focus();
        }
    }

    private void OnInputBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter)
        {
            CommitValueInput();
            e.Handled = true;
        }
        else if (e.Key is Key.Escape)
        {
            CancelValueInput();
            e.Handled = true;
        }
    }

    private KnobKey ToKnobKey(Key key, ModifierKeys modifiers) => KnobInput.FromKeyName(
        key.ToString(), modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Alt), IsValueInputEnabled);

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // 先に処理されたキー（Handled）はここへ来ない
        if (HandleKey(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double radius = size / 2 - 3;
        if (radius <= 0)
        {
            return;
        }

        // フォーカス中は輪の外側（余白の 3 ピクセル）に枠を描き、操作中のつまみを分かるようにする
        if (IsKeyboardFocused)
        {
            dc.DrawEllipse(null, FocusPen, center, radius + 1.5, radius + 1.5);
        }

        // DAW 風：外側に溝の輪（全範囲）と値までの輪（アクセント色）、内側に暗いつまみと指示線
        double ring = Math.Max(1.5, radius * 0.16);
        double ratio = KnobMath.Ratio(Value, Minimum, Maximum);
        DrawArc(dc, center, radius - ring / 2, StartAngle, SweepAngle, TrackPen(ring));
        if (ratio > 0)
        {
            DrawArc(dc, center, radius - ring / 2, StartAngle, SweepAngle * ratio, ValuePen(ring));
        }

        double body = radius - ring - 1.5;
        if (body <= 0)
        {
            return;
        }

        dc.DrawEllipse(ThemeBrushes.Control, BodyPen, center, body, body);
        (double x, double y) = KnobMath.PointOnCircle(center.X, center.Y, body * 0.85, StartAngle + SweepAngle * ratio);
        dc.DrawLine(PointerPen, center, new Point(x, y));
    }

    private static readonly Pen BodyPen = ThemeBrushes.CreatePen(DawPalette.Border, 1);
    private static readonly Pen PointerPen = CreatePointerPen();
    private static readonly Pen FocusPen = ThemeBrushes.CreatePen(DawPalette.Accent, 1.5);

    private static Style CreateNoFocusVisualStyle()
    {
        var style = new Style();
        style.Seal();
        return style;
    }

    private static Pen CreatePointerPen()
    {
        var pen = new Pen(ThemeBrushes.Text, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static Pen TrackPen(double thickness)
    {
        var pen = new Pen(ThemeBrushes.Input, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static Pen ValuePen(double thickness)
    {
        var pen = new Pen(ThemeBrushes.Accent, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static void DrawArc(DrawingContext dc, Point center, double radius, double startDegrees, double sweepDegrees, Pen pen)
    {
        (double sx, double sy) = KnobMath.PointOnCircle(center.X, center.Y, radius, startDegrees);
        (double ex, double ey) = KnobMath.PointOnCircle(center.X, center.Y, radius, startDegrees + sweepDegrees);
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(new Point(sx, sy), false, false);
            g.ArcTo(new Point(ex, ey), new Size(radius, radius), 0, KnobMath.IsLargeArc(sweepDegrees), SweepDirection.Clockwise, true, false);
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (e.ClickCount == 2)
        {
            Value = DefaultValue;
            return;
        }

        _dragStart = e.GetPosition(this);
        _valueAtDragStart = Value;
        CaptureMouse();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured)
        {
            return;
        }

        double dy = _dragStart.Y - e.GetPosition(this).Y;
        double scale = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 1;
        Value = Math.Clamp(_valueAtDragStart + dy / PixelsForFullRange * (Maximum - Minimum) * scale, Minimum, Maximum);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    /// <inheritdoc />
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double step = SmallChange * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 1);
        Value = Math.Clamp(Value + Math.Sign(e.Delta) * step * (Maximum - Minimum), Minimum, Maximum);
        e.Handled = true;
    }
}
