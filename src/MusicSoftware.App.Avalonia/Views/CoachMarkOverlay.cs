using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using MusicSoftware.Core.Help;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>
/// 機能ツアーのコーチマーク（WPF 版と同じ見た目と操作）。メイン画面全体に重ね、案内する部品の所だけを残して暗くし、
/// 囲みの枠と吹き出し（進み具合・見出し・説明・戻る・スキップ・次へ）を出す。下の画面は操作できない。
/// キーは → / Enter で次へ、← で戻る、Esc でスキップ。
/// </summary>
public sealed class CoachMarkOverlay : Canvas
{
    /// <summary>吹き出しの幅の上限</summary>
    public const double BubbleMaxWidth = 380;

    private readonly global::Avalonia.Controls.Shapes.Path _shade = new() { Fill = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)) };
    private readonly Border _frame = new() { BorderBrush = ThemeBrushes.Accent, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(4), IsHitTestVisible = false };
    private readonly Border _bubble;
    private Func<TourRect?> _locate = () => null;

    /// <summary>作成する（隠した状態）。</summary>
    public CoachMarkOverlay()
    {
        IsVisible = false;
        Focusable = true;
        Background = Brushes.Transparent;   // 下の画面をクリックできないようにする
        ProgressText = new TextBlock { Classes = { "dim" } };
        TitleText = new TextBlock { FontSize = 16, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        BodyText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        BackButton = new Button { Content = "戻る", MinWidth = 70 };
        SkipButton = new Button { Content = "スキップ", MinWidth = 70, Margin = new Thickness(6, 0, 0, 0) };
        NextButton = new Button { Content = "次へ", MinWidth = 80, Margin = new Thickness(6, 0, 0, 0), Classes = { "accent" } };
        BackButton.Click += (_, _) => BackRequested?.Invoke(this, EventArgs.Empty);
        SkipButton.Click += (_, _) => SkipRequested?.Invoke(this, EventArgs.Empty);
        NextButton.Click += (_, _) => NextRequested?.Invoke(this, EventArgs.Empty);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(BackButton);
        buttons.Children.Add(SkipButton);
        buttons.Children.Add(NextButton);
        var content = new StackPanel();
        content.Children.Add(ProgressText);
        content.Children.Add(TitleText);
        content.Children.Add(BodyText);
        content.Children.Add(buttons);
        _bubble = new Border
        {
            Background = ThemeBrushes.SurfaceRaised,
            BorderBrush = ThemeBrushes.Accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14),
            MaxWidth = BubbleMaxWidth,
            Child = content,
        };
        Children.Add(_shade);
        Children.Add(_frame);
        Children.Add(_bubble);
        SizeChanged += (_, _) => UpdatePlacement();
    }

    /// <summary>「次へ」（最後は「終わる」）</summary>
    public event EventHandler? NextRequested;

    /// <summary>「戻る」</summary>
    public event EventHandler? BackRequested;

    /// <summary>「スキップ」</summary>
    public event EventHandler? SkipRequested;

    /// <summary>進み具合（例 3 / 17）</summary>
    internal TextBlock ProgressText { get; }

    /// <summary>見出し</summary>
    internal TextBlock TitleText { get; }

    /// <summary>説明</summary>
    internal TextBlock BodyText { get; }

    /// <summary>戻る</summary>
    internal Button BackButton { get; }

    /// <summary>スキップ</summary>
    internal Button SkipButton { get; }

    /// <summary>次へ・終わる</summary>
    internal Button NextButton { get; }

    /// <summary>今囲んでいる四角（囲んでいなければ null）</summary>
    internal TourRect? Highlight { get; private set; }

    /// <summary>吹き出しの左上</summary>
    internal Point BubblePosition => new(GetLeft(_bubble), GetTop(_bubble));

    /// <summary>
    /// 今の場所を出す。囲む部品の位置は <paramref name="locate"/> で求める（大きさが変わったときも求め直す。見つからなければ null で、吹き出しを中央に出す）。
    /// </summary>
    public void Show(TourSession session, Func<TourRect?> locate)
    {
        ArgumentNullException.ThrowIfNull(session);
        _locate = locate ?? throw new ArgumentNullException(nameof(locate));
        ProgressText.Text = session.ProgressText;
        TitleText.Text = session.Current.Title;
        BodyText.Text = session.Current.Text;
        BackButton.IsEnabled = session.CanGoBack;
        NextButton.Content = session.IsLast ? "終わる" : "次へ";
        IsVisible = true;
        UpdatePlacement();
        Focus();
    }

    /// <summary>隠す。</summary>
    public void Hide()
    {
        IsVisible = false;
        _locate = () => null;
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Right:
            case Key.Enter:
                e.Handled = true;
                NextRequested?.Invoke(this, EventArgs.Empty);
                break;
            case Key.Left:
                e.Handled = true;
                BackRequested?.Invoke(this, EventArgs.Empty);
                break;
            case Key.Escape:
                e.Handled = true;
                SkipRequested?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    /// <summary>暗い面・囲み・吹き出しの位置を今の大きさで決め直す。</summary>
    private void UpdatePlacement()
    {
        var area = new TourRect(0, 0, Bounds.Width, Bounds.Height);
        TourRect? target = IsVisible && _locate() is { } found ? CoachMarkLayout.Inflate(found, area) : null;
        Highlight = target;
        var full = new RectangleGeometry(new Rect(0, 0, area.Width, area.Height));
        _shade.Data = target is { } t
            ? new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(new Rect(t.X, t.Y, t.Width, t.Height)))
            : full;
        _frame.IsVisible = target is not null;
        if (target is { } h)
        {
            SetLeft(_frame, h.X);
            SetTop(_frame, h.Y);
            _frame.Width = h.Width;
            _frame.Height = h.Height;
        }

        _bubble.Measure(new Size(Math.Min(BubbleMaxWidth, Math.Max(0, area.Width - (CoachMarkLayout.Gap * 2))), double.PositiveInfinity));
        (double x, double y) = CoachMarkLayout.PlaceBubble(area, target, _bubble.DesiredSize.Width, _bubble.DesiredSize.Height);
        SetLeft(_bubble, x);
        SetTop(_bubble, y);
    }
}
