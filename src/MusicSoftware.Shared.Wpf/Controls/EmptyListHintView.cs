using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MusicSoftware.Core.Help;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// 一覧が空のときに、次に何をすればよいかの文（と最初の操作のボタン）を出す部品（Issue #190、詳細設計書 2.33）。
/// 一覧と同じ場所に重ねて置く。文の周りは素通しなので、一覧へのドラッグ＆ドロップやクリックはそのまま届く。
/// </summary>
/// <remarks>
/// 使い方：<c>&lt;c:EmptyListHintView Items="{Binding Recordings}" Hint="{x:Static h:EmptyListHints.Recordings}" /&gt;</c>。
/// <see cref="Items"/> を渡さないときは、<see cref="Hint"/> があれば出す（どの案内を出すかを ViewModel が決める画面用）。
/// </remarks>
public sealed class EmptyListHintView : StackPanel
{
    /// <summary>空かどうかを見る一覧</summary>
    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(IEnumerable), typeof(EmptyListHintView), new PropertyMetadata(null, OnItemsChanged));

    /// <summary>出す案内（null なら出さない）</summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(
        nameof(Hint), typeof(EmptyListHint), typeof(EmptyListHintView), new PropertyMetadata(null, OnHintChanged));

    /// <summary>ボタンを押したときのコマンド</summary>
    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(
        nameof(Command), typeof(ICommand), typeof(EmptyListHintView), new PropertyMetadata(null, OnCommandChanged));

    private readonly TextBlock _text;
    private readonly Button _button;

    /// <summary>作る。</summary>
    public EmptyListHintView()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Margin = new Thickness(12);
        MaxWidth = 360;
        _text = new TextBlock
        {
            Foreground = ThemeBrushes.TextDim,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            IsHitTestVisible = false,
        };
        _button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
            Padding = new Thickness(10, 2, 10, 2),
            Visibility = Visibility.Collapsed,
        };
        Children.Add(_text);
        Children.Add(_button);
        Update();
    }

    /// <summary>空かどうかを見る一覧</summary>
    public IEnumerable? Items
    {
        get => (IEnumerable?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>出す案内（null なら出さない）</summary>
    public EmptyListHint? Hint
    {
        get => (EmptyListHint?)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <summary>ボタンを押したときのコマンド</summary>
    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <summary>案内を出しているか</summary>
    public bool IsShowing => Visibility == Visibility.Visible;

    /// <summary>出している文（テスト用）</summary>
    public string MessageText => _text.Text;

    /// <summary>ボタン（テスト用）</summary>
    public Button ActionButton => _button;

    private static void OnItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (EmptyListHintView)d;
        if (e.OldValue is INotifyCollectionChanged oldItems)
        {
            oldItems.CollectionChanged -= view.OnCollectionChanged;
        }

        if (e.NewValue is INotifyCollectionChanged newItems)
        {
            newItems.CollectionChanged += view.OnCollectionChanged;
        }

        view.Update();
    }

    private static void OnHintChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((EmptyListHintView)d).Update();

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((EmptyListHintView)d)._button.Command = (ICommand?)e.NewValue;

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Update();

    private void Update()
    {
        EmptyListHint? hint = Hint;
        bool show = EmptyListHints.ShouldShow(EmptyListHints.CountOf(Items), hint?.Message);
        _text.Text = hint?.Message ?? "";
        _button.Content = hint?.ActionLabel;
        _button.Visibility = show && hint!.ActionLabel is not null ? Visibility.Visible : Visibility.Collapsed; // 出すのは案内があるときだけ
        Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }
}
