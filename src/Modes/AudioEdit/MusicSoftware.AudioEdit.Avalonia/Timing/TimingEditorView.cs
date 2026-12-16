using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Timing;
using MusicSoftware.Core.Platform;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.AudioEdit.Avalonia.Timing;

/// <summary>
/// タイミング編集の波形（Avalonia 版。WPF 版の TimingEditorView と同じ見た目・操作）。
/// 表示範囲の波形・拍のグリッド・打点の印を描き、印のドラッグで動かす。
/// 操作：印をドラッグで移動（Ctrl+クリック、Mac は ⌘+クリックで複数選択）、何もない所をダブルクリックで印を足す、
/// ホイールで拡大縮小、Shift+ホイールで左右に移動、Delete（Mac の delete キー＝Back も）で選んだ印を消す、←→ で選んだ印を 5ms ずつ動かす。
/// 横スクロールバーは使わない。
/// </summary>
public sealed class TimingEditorView : Control
{
    /// <summary>ページの ViewModel</summary>
    public static readonly StyledProperty<TimingPageViewModel?> PageProperty =
        AvaloniaProperty.Register<TimingEditorView, TimingPageViewModel?>(nameof(Page));

    /// <summary>印に当たったとみなす距離（ピクセル）</summary>
    public const double HitPixels = 6;

    /// <summary>←→ キー1回で動かす量（ミリ秒）</summary>
    public const int NudgeMilliseconds = 5;

    private static readonly IBrush BackgroundBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1C));
    private static readonly IPen WavePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x60, 0x6A, 0x78)), 1);
    private static readonly IPen BeatPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x90, 0x9A, 0xA4, 0xB0)), 1);
    private static readonly IPen SubPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x40, 0x9A, 0xA4, 0xB0)), 1);
    private static readonly IPen MarkerPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x3D, 0xA5, 0xF4)), 1.5);
    private static readonly IPen MovedPen = new ImmutablePen(Brushes.Orange.ToImmutable(), 1.5);
    private static readonly IPen SelectedPen = new ImmutablePen(Brushes.White.ToImmutable(), 2.5);
    private static readonly IPen OriginPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xA5, 0x00)), 1, new ImmutableDashStyle(DashStyle.Dash.Dashes, 0));

    private TimingPageViewModel? _observedPage;
    private int _dragIndex = -1;
    private TimingPageViewModel? _dragPage;

    static TimingEditorView()
    {
        FocusableProperty.OverrideDefaultValue<TimingEditorView>(true);
        ClipToBoundsProperty.OverrideDefaultValue<TimingEditorView>(true);
        AffectsRender<TimingEditorView>(PageProperty);
    }

    /// <summary>画面の下に出す操作の説明（Mac では Ctrl を ⌘、Shift を ⇧ と書く）。</summary>
    public static string HelpText { get; } = HelpTextFor(OsInfo.Current);

    /// <summary>ページの ViewModel</summary>
    public TimingPageViewModel? Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    /// <summary>ドラッグ中の印の番号（なければ -1）</summary>
    public int DragIndex => _dragIndex;

    /// <summary>OS に合わせた操作の説明。</summary>
    public static string HelpTextFor(OsKind os) =>
        KeyMapping.GestureText("印をドラッグで移動・Ctrl+クリックで複数選択・空いた所をダブルクリックで印を追加・ホイールで拡大・Shift+ホイールで移動・←→で5msずつ動かす", os);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.FillRectangle(BackgroundBrush, area);
        TimingPageViewModel? page = Page;
        AudioClip? clip = page?.Clip;
        if (page is null || clip is null || area.Width < 2 || page.ViewEnd <= page.ViewStart)
        {
            return;
        }

        int width = (int)area.Width;
        double mid = area.Height / 2;

        // 波形（元の音）
        float[] peaks = clip.ComputePeaks(page.ViewStart, page.ViewEnd, width);
        var wave = new StreamGeometry();
        using (StreamGeometryContext g = wave.Open())
        {
            for (int x = 0; x < peaks.Length; x++)
            {
                double h = Math.Max(0.5, peaks[x] * (mid - 4));
                g.BeginFigure(new Point(x, mid - h), false);
                g.LineTo(new Point(x, mid + h));
                g.EndFigure(false);
            }
        }

        context.DrawGeometry(null, WavePen, wave);

        DrawGrid(context, page, area);

        // 印：動かしたものは元の位置（点線）と動かした先（オレンジ）を結ぶ
        IReadOnlyCollection<int> selected = page.SelectedIndices;
        for (int i = 0; i < page.Markers.Count; i++)
        {
            TimingMarker m = page.Markers[i];
            double xt = ToX(m.TargetFrame);
            if (m.IsMoved)
            {
                double xs = ToX(m.SourceFrame);
                context.DrawLine(OriginPen, new Point(xs, 0), new Point(xs, area.Height));
                context.DrawLine(OriginPen, new Point(xs, 8), new Point(xt, 8));
            }

            IPen pen = selected.Contains(i) ? SelectedPen : m.IsMoved ? MovedPen : MarkerPen;
            context.DrawLine(pen, new Point(xt, 0), new Point(xt, area.Height));
            context.FillRectangle(pen.Brush!, new Rect(xt - 3, 0, 6, 6));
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

        Focus();
        bool additive = KeyMapping.IsCtrl(e.KeyModifiers, OsInfo.Current);
        if (PressAt(e.GetPosition(this).X, e.ClickCount, additive))
        {
            if (_dragIndex >= 0)
            {
                e.Pointer.Capture(this);
            }

            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        bool pressed = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;
        Cursor = new Cursor(MoveTo(e.GetPosition(this).X, pressed) ? StandardCursorType.SizeWestEast : StandardCursorType.Arrow);
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndDrag();
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (WheelAt(e.GetPosition(this).X, e.Delta.Y, e.KeyModifiers.HasFlag(KeyModifiers.Shift)))
        {
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (HandleKey(e.Key))
        {
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PageProperty)
        {
            if (_observedPage is not null)
            {
                _observedPage.PropertyChanged -= OnPagePropertyChanged;
            }

            _observedPage = change.NewValue as TimingPageViewModel;
            if (_observedPage is not null)
            {
                _observedPage.PropertyChanged += OnPagePropertyChanged;
            }
        }
    }

    /// <summary>
    /// 押したときの処理。何もない所のダブルクリックで印を足す、印の上なら選ぶ（Ctrl なしならドラッグを始める）、
    /// 何もない所を Ctrl なしで押したら選択を外す。音がないときは何もしないで false。
    /// </summary>
    internal bool PressAt(double x, int clickCount, bool additive)
    {
        TimingPageViewModel? page = Page;
        if (page?.Clip is null)
        {
            return false;
        }

        int hit = HitTest(page, x);
        if (clickCount == 2 && hit < 0)
        {
            page.AddMarker(ToFrame(x));
        }
        else if (hit >= 0)
        {
            page.SelectMarker(hit, additive);
            if (!additive)
            {
                _dragIndex = hit;
                _dragPage = page;
                page.BeginMarkerDrag();   // 離すまでを1手として元に戻せるようにする
            }
        }
        else if (!additive)
        {
            page.ClearSelection();
        }

        return true;
    }

    /// <summary>動かしたときの処理。ドラッグ中なら印を動かす。印の上（またはドラッグ中）なら true（左右の矢印のカーソルにする）。</summary>
    internal bool MoveTo(double x, bool leftPressed)
    {
        TimingPageViewModel? page = Page;
        if (page is null)
        {
            return false;
        }

        if (_dragIndex >= 0 && leftPressed)
        {
            page.MoveMarker(_dragIndex, ToFrame(x));
        }

        return _dragIndex >= 0 || HitTest(page, x) >= 0;
    }

    /// <summary>ホイールの処理。Shift なら左右に移動、それ以外は x の位置を中心に拡大（上向き）・縮小（下向き）。音がないときは false。</summary>
    internal bool WheelAt(double x, double deltaY, bool shift)
    {
        TimingPageViewModel? page = Page;
        if (page?.Clip is null)
        {
            return false;
        }

        int width = page.ViewEnd - page.ViewStart;
        if (shift)
        {
            page.Pan(-Math.Sign(deltaY) * width / 8);
        }
        else
        {
            page.Zoom(ToFrame(x), deltaY > 0 ? 0.8 : 1.25);
        }

        return true;
    }

    /// <summary>キーの処理。Delete・Back で選んだ印を消す、←→で動かす。処理したら true。</summary>
    internal bool HandleKey(Key key)
    {
        TimingPageViewModel? page = Page;
        if (page is null)
        {
            return false;
        }

        switch (key)
        {
            case Key.Delete:
            case Key.Back:
                page.RemoveSelectedCommand.Execute(null);
                return true;
            case Key.Left:
                page.NudgeSelected(-NudgeMilliseconds);
                return true;
            case Key.Right:
                page.NudgeSelected(NudgeMilliseconds);
                return true;
            default:
                return false;
        }
    }

    /// <summary>ドラッグを終える。</summary>
    internal void EndDrag()
    {
        _dragIndex = -1;
        TimingPageViewModel? page = _dragPage;
        _dragPage = null;
        page?.EndMarkerDrag();
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    private void DrawGrid(DrawingContext context, TimingPageViewModel page, Rect area)
    {
        BeatGrid grid = page.Grid;
        double step = grid.StepSeconds(page.SelectedGrid.Division, page.Triplet);
        double startSec = (double)page.ViewStart / AudioClip.SampleRate;
        double endSec = (double)page.ViewEnd / AudioClip.SampleRate;

        // 線が混み合う（4px 未満）ときは拍の線だけにする
        double pxPerSec = area.Width / (endSec - startSec);
        double drawStep = step * pxPerSec >= 4 ? step : grid.BeatSeconds;
        if (drawStep * pxPerSec < 2)
        {
            return;
        }

        long first = (long)Math.Ceiling((startSec - grid.FirstBeatSeconds) / drawStep);
        for (long k = first; ; k++)
        {
            double t = grid.FirstBeatSeconds + k * drawStep;
            if (t > endSec)
            {
                break;
            }

            double beats = (t - grid.FirstBeatSeconds) / grid.BeatSeconds;
            bool onBeat = Math.Abs(beats - Math.Round(beats)) < 1e-6;
            double x = (t - startSec) * pxPerSec;
            context.DrawLine(onBeat ? BeatPen : SubPen, new Point(x, 0), new Point(x, area.Height));
            if (onBeat && Math.Round(beats) % 4 == 0 && pxPerSec * grid.BeatSeconds * 4 > 30)
            {
                // 小節（4拍ごと）の番号
                var text = new FormattedText(
                    (Math.Round(beats) / 4 + 1).ToString(CultureInfo.InvariantCulture),
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    Typeface.Default,
                    10,
                    Brushes.Gray);
                context.DrawText(text, new Point(x + 2, area.Height - 14));
            }
        }
    }

    private double ToX(int frame)
    {
        TimingPageViewModel page = Page!;
        return (double)(frame - page.ViewStart) / (page.ViewEnd - page.ViewStart) * Bounds.Width;
    }

    private int ToFrame(double x)
    {
        TimingPageViewModel page = Page!;
        return page.ViewStart + (int)Math.Round(x / Math.Max(1, Bounds.Width) * (page.ViewEnd - page.ViewStart));
    }

    /// <summary>x の近くにある印（動かした先）の番号。なければ -1。</summary>
    private int HitTest(TimingPageViewModel page, double x)
    {
        int best = -1;
        double bestDistance = HitPixels;
        for (int i = 0; i < page.Markers.Count; i++)
        {
            double distance = Math.Abs(ToX(page.Markers[i].TargetFrame) - x);
            if (distance <= bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }
}
