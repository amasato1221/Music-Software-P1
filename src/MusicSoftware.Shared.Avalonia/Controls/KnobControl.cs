using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Avalonia.Automation;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// つまみ（WPF 版と同じ動き）。上下ドラッグまたはホイールで値を変える（Shift で細かく）。ダブルクリックで既定値に戻す。
/// フォーカス中は ↑↓←→（Shift で細かく）・PageUp/PageDown・Home（既定値）でも動かせ、輪の外側に枠を出す。
/// IsValueInputEnabled が true なら Enter・F2 で数値の入力欄を出す（Enter で確定、Esc で取り消し、ほかを押すと確定）。
/// Minimum・Maximum・Value・SmallChange は RangeBase のものを使う。
/// </summary>
public sealed class KnobControl : RangeBase
{
    /// <summary>既定値（ダブルクリックで戻る値）</summary>
    public static readonly StyledProperty<double> DefaultValueProperty =
        AvaloniaProperty.Register<KnobControl, double>(nameof(DefaultValue));

    /// <summary>数値の入力欄を使えるか（値と表示の単位が同じエフェクトのつまみだけで使う）</summary>
    public static readonly StyledProperty<bool> IsValueInputEnabledProperty =
        AvaloniaProperty.Register<KnobControl, bool>(nameof(IsValueInputEnabled));

    /// <summary>指定がないときの大きさ（幅・高さ）</summary>
    public const double DefaultSize = 48;

    /// <summary>指定がないときの最大値</summary>
    public const double DefaultMaximum = 1;

    /// <summary>指定がないときのホイール1回の量（範囲に対する割合）</summary>
    public const double DefaultSmallChange = 0.01;

    /// <summary>端から端まで動かすのに必要なドラッグ量（ピクセル）</summary>
    public const double PixelsForFullRange = 200;

    private const double StartAngle = -135;
    private const double SweepAngle = 270;
    private static readonly IPen BodyPen = ThemeBrushes.CreatePen(DawPalette.Border, 1);
    private static readonly IPen PointerPen = ThemeBrushes.CreatePen(DawPalette.Text, 2, PenLineCap.Round);
    private static readonly IPen FocusPen = ThemeBrushes.CreatePen(DawPalette.Accent, 1.5);
    private Point _dragStart;
    private double _valueAtDragStart;
    private bool _dragging;
    private Popup? _inputPopup;
    private TextBox? _inputBox;
    private bool _editing;

    static KnobControl()
    {
        FocusableProperty.OverrideDefaultValue<KnobControl>(true);

        // 初期値は「既定値」として持つ（ローカル値で代入するとスタイルやテンプレートの指定より優先されてしまうため。WPF 版の不具合 PR #57 と同じ）
        MaximumProperty.OverrideDefaultValue<KnobControl>(DefaultMaximum);
        SmallChangeProperty.OverrideDefaultValue<KnobControl>(DefaultSmallChange);
        WidthProperty.OverrideDefaultValue<KnobControl>(DefaultSize);
        HeightProperty.OverrideDefaultValue<KnobControl>(DefaultSize);
        AffectsRender<KnobControl>(ValueProperty, MinimumProperty, MaximumProperty, IsFocusedProperty);

        // フォーカスの枠は Render で輪の外側に描く（標準の四角い枠は出さない）
        FocusAdornerProperty.OverrideDefaultValue<KnobControl>(null);
    }

    /// <summary>既定値</summary>
    public double DefaultValue
    {
        get => GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    /// <summary>数値の入力欄を使えるか</summary>
    public bool IsValueInputEnabled
    {
        get => GetValue(IsValueInputEnabledProperty);
        set => SetValue(IsValueInputEnabledProperty, value);
    }

    /// <summary>ドラッグ中か</summary>
    public bool IsDragging => _dragging;

    /// <summary>数値の入力欄を出しているか</summary>
    public bool IsEditing => _editing;

    /// <summary>数値の入力欄（一度も出していないときは null）</summary>
    public TextBox? InputBox => _inputBox;

    /// <summary>このキーをつまみで扱うか（メイン画面のショートカットより優先させるかの判定に使う）。</summary>
    public bool HandlesKey(Key key, KeyModifiers modifiers) => ToKnobKey(key, modifiers) != KnobKey.None;

    /// <summary>キー操作を行う。扱ったら true。</summary>
    public bool HandleKey(Key key, KeyModifiers modifiers)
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

        Value = KnobInput.ValueForKey(action, modifiers.HasFlag(KeyModifiers.Shift), Value, Minimum, Maximum, SmallChange, DefaultValue);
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
                MinWidth = Math.Max(Bounds.Width, 56),
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            ToolTip.SetTip(_inputBox, "数値を入力して Enter（Esc で取り消し）");
            _inputBox.KeyDown += OnInputBoxKeyDown;
            _inputBox.LostFocus += (_, _) => CommitValueInput(refocus: false);
            _inputPopup = new Popup
            {
                Child = _inputBox,
                PlacementTarget = this,
                Placement = PlacementMode.Center,
                IsLightDismissEnabled = true,
            };

            // 欄の外をクリックして閉じたときも確定する（Enter・Esc で閉じたときは先に _editing が false になっている）
            _inputPopup.Closed += (_, _) => CommitValueInput(refocus: false);

            // 配色などのスタイルを受け継ぐため、つまみの論理的な子にする
            LogicalChildren.Add(_inputPopup);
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

    private void OnInputBoxKeyDown(object? sender, KeyEventArgs e)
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

    private KnobKey ToKnobKey(Key key, KeyModifiers modifiers) => KnobInput.FromKeyName(
        key.ToString(), modifiers.HasFlag(KeyModifiers.Control), modifiers.HasFlag(KeyModifiers.Alt), IsValueInputEnabled);

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // 先に処理されたキー（Handled）はここへ来ない
        if (HandleKey(e.Key, e.KeyModifiers))
        {
            e.Handled = true;
        }
    }

    /// <summary>ドラッグで動かした量（上が正、ピクセル）から値を求める。Shift なら 10 分の 1 の細かさにする。</summary>
    public static double ValueFromDrag(double startValue, double deltaUp, double minimum, double maximum, bool fine)
    {
        double scale = fine ? 0.1 : 1;
        return Math.Clamp(startValue + deltaUp / PixelsForFullRange * (maximum - minimum) * scale, minimum, maximum);
    }

    /// <summary>ホイール1回分で値を求める（上向きが正）。Shift なら 10 分の 1 の細かさにする。</summary>
    public static double ValueFromWheel(double value, double wheelDelta, double smallChange, double minimum, double maximum, bool fine)
    {
        double step = smallChange * (fine ? 0.1 : 1);
        return Math.Clamp(value + Math.Sign(wheelDelta) * step * (maximum - minimum), minimum, maximum);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        Size size = Bounds.Size;
        double diameter = Math.Min(size.Width, size.Height);
        var center = new Point(size.Width / 2, size.Height / 2);
        double radius = diameter / 2 - 3;
        if (radius <= 0)
        {
            return;
        }

        // フォーカス中は輪の外側（余白の 3 ピクセル）に枠を描き、操作中のつまみを分かるようにする
        if (IsFocused)
        {
            context.DrawEllipse(null, FocusPen, center, radius + 1.5, radius + 1.5);
        }

        // DAW 風：外側に溝の輪（全範囲）と値までの輪（アクセント色）、内側に暗いつまみと指示線
        double ring = Math.Max(1.5, radius * 0.16);
        double ratio = KnobMath.Ratio(Value, Minimum, Maximum);
        DrawArc(context, center, radius - ring / 2, StartAngle, SweepAngle, ThemeBrushes.CreatePen(DawPalette.Input, ring, PenLineCap.Round));
        if (ratio > 0)
        {
            DrawArc(context, center, radius - ring / 2, StartAngle, SweepAngle * ratio, ThemeBrushes.CreatePen(DawPalette.Accent, ring, PenLineCap.Round));
        }

        double body = radius - ring - 1.5;
        if (body <= 0)
        {
            return;
        }

        context.DrawEllipse(ThemeBrushes.Control, BodyPen, center, body, body);
        (double x, double y) = KnobMath.PointOnCircle(center.X, center.Y, body * 0.85, StartAngle + SweepAngle * ratio);
        context.DrawLine(PointerPen, center, new Point(x, y));
    }

    /// <summary>読み上げソフト用（名前と値を読めるスライダーとして見せる。Issue #126）</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new KnobAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        e.Handled = true;
        if (e.ClickCount == 2)
        {
            Value = DefaultValue;
            return;
        }

        _dragStart = e.GetPosition(this);
        _valueAtDragStart = Value;
        _dragging = true;
        e.Pointer.Capture(this);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
        {
            return;
        }

        double deltaUp = _dragStart.Y - e.GetPosition(this).Y;
        Value = ValueFromDrag(_valueAtDragStart, deltaUp, Minimum, Maximum, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Value = ValueFromWheel(Value, e.Delta.Y, SmallChange, Minimum, Maximum, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        e.Handled = true;
    }

    private static void DrawArc(DrawingContext context, Point center, double radius, double startDegrees, double sweepDegrees, IPen pen)
    {
        (double sx, double sy) = KnobMath.PointOnCircle(center.X, center.Y, radius, startDegrees);
        (double ex, double ey) = KnobMath.PointOnCircle(center.X, center.Y, radius, startDegrees + sweepDegrees);
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(new Point(sx, sy), false);
            g.ArcTo(new Point(ex, ey), new Size(radius, radius), 0, KnobMath.IsLargeArc(sweepDegrees), SweepDirection.Clockwise);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
    }
}
