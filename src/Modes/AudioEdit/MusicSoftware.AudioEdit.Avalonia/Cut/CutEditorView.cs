using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Cut;
using MusicSoftware.Core.Platform;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.AudioEdit.Avalonia.Cut;

/// <summary>
/// 切り貼りの波形（Avalonia 版。WPF 版の CutEditorView と同じ見た目・操作、Issue #170）。
/// 操作をかけた後の音の表示範囲の波形と選んだ範囲を描き、ドラッグで範囲を選ぶ。
/// 操作：ドラッグで範囲を選ぶ（クリックだけなら選択を外す）、ホイールで拡大縮小、Shift+ホイールで左右に移動、
/// Delete（Mac の delete キー＝Back も）で範囲を消して詰める。横スクロールバーは使わない。
/// </summary>
public sealed class CutEditorView : Control
{
    /// <summary>ページの ViewModel</summary>
    public static readonly StyledProperty<CutPageViewModel?> PageProperty =
        AvaloniaProperty.Register<CutEditorView, CutPageViewModel?>(nameof(Page));

    private static readonly IBrush BackgroundBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1C));
    private static readonly IPen WavePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x60, 0x6A, 0x78)), 1);
    private static readonly IBrush SelectionBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x50, 0x3D, 0xA5, 0xF4));
    private static readonly IPen SelectionPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x3D, 0xA5, 0xF4)), 1);

    private CutPageViewModel? _observedPage;
    private int _anchor = -1;

    static CutEditorView()
    {
        FocusableProperty.OverrideDefaultValue<CutEditorView>(true);
        ClipToBoundsProperty.OverrideDefaultValue<CutEditorView>(true);
        AffectsRender<CutEditorView>(PageProperty);
    }

    /// <summary>作成する。</summary>
    public CutEditorView()
    {
        Cursor = new Cursor(StandardCursorType.Ibeam);
    }

    /// <summary>画面の下に出す操作の説明（Mac では Shift を ⇧ と書く）。</summary>
    public static string HelpText { get; } = HelpTextFor(OsInfo.Current);

    /// <summary>ページの ViewModel</summary>
    public CutPageViewModel? Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    /// <summary>ドラッグを始めた位置（フレーム、ドラッグしていなければ -1）</summary>
    public int Anchor => _anchor;

    /// <summary>OS に合わせた操作の説明。</summary>
    public static string HelpTextFor(OsKind os) =>
        KeyMapping.GestureText("波形をドラッグで範囲を選ぶ・クリックで選択を外す・ホイールで拡大・Shift+ホイールで移動・Delete で範囲を消して詰める", os);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.FillRectangle(BackgroundBrush, area);
        CutPageViewModel? page = Page;
        AudioClip? clip = page?.Result;
        if (page is null || clip is null || area.Width < 2 || page.ViewEnd <= page.ViewStart)
        {
            return;
        }

        if (page.HasSelection)
        {
            double x1 = Math.Max(0, ToX(page.SelectionStart));
            double x2 = Math.Min(area.Width, ToX(page.SelectionEnd));
            if (x2 > x1)
            {
                context.FillRectangle(SelectionBrush, new Rect(x1, 0, Math.Max(1, x2 - x1), area.Height));
                context.DrawLine(SelectionPen, new Point(x1, 0), new Point(x1, area.Height));
                context.DrawLine(SelectionPen, new Point(x2, 0), new Point(x2, area.Height));
            }
        }

        double mid = area.Height / 2;
        float[] peaks = clip.ComputePeaks(page.ViewStart, page.ViewEnd, (int)area.Width);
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
        if (PressAt(e.GetPosition(this).X))
        {
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        DragTo(e.GetPosition(this).X, e.GetCurrentPoint(this).Properties.IsLeftButtonPressed);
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

            _observedPage = change.NewValue as CutPageViewModel;
            if (_observedPage is not null)
            {
                _observedPage.PropertyChanged += OnPagePropertyChanged;
            }
        }
    }

    /// <summary>押したときの処理。選択を外してドラッグを始める。音がないときは何もしないで false。</summary>
    internal bool PressAt(double x)
    {
        CutPageViewModel? page = Page;
        if (page?.Result is null)
        {
            return false;
        }

        _anchor = ToFrame(x);
        page.ClearSelection();
        return true;
    }

    /// <summary>動かしたときの処理。ドラッグ中なら押した位置からの範囲を選ぶ。</summary>
    internal void DragTo(double x, bool leftPressed)
    {
        if (_anchor >= 0 && leftPressed && Page is { } page)
        {
            page.Select(_anchor, ToFrame(x));
        }
    }

    /// <summary>ドラッグを終える。</summary>
    internal void EndDrag() => _anchor = -1;

    /// <summary>ホイールの処理。Shift なら左右に移動、それ以外は x の位置を中心に拡大（上向き）・縮小（下向き）。音がないときは false。</summary>
    internal bool WheelAt(double x, double deltaY, bool shift)
    {
        CutPageViewModel? page = Page;
        if (page?.Result is null)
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

    /// <summary>キーの処理。Delete・Back で範囲を消して詰める。処理したら true。</summary>
    internal bool HandleKey(Key key)
    {
        if (key is not (Key.Delete or Key.Back) || Page is not { } page)
        {
            return false;
        }

        page.DeleteCommand.Execute(null);
        return true;
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    private double ToX(int frame)
    {
        CutPageViewModel page = Page!;
        return (double)(frame - page.ViewStart) / (page.ViewEnd - page.ViewStart) * Bounds.Width;
    }

    private int ToFrame(double x)
    {
        CutPageViewModel page = Page!;
        double width = Math.Max(1, Bounds.Width);
        return page.ViewStart + (int)Math.Round(Math.Clamp(x, 0, width) / width * (page.ViewEnd - page.ViewStart));
    }
}
