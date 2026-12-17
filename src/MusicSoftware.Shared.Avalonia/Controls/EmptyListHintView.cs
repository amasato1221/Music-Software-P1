using System.Collections;
using System.Collections.Specialized;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MusicSoftware.Core.Help;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// 一覧が空のときに、次に何をすればよいかの文（と最初の操作のボタン）を出す部品（WPF 版と同じ動き。Issue #190、詳細設計書 2.33）。
/// 一覧と同じ場所に重ねて置く。文の周りは素通しなので、一覧へのドラッグ＆ドロップやクリックはそのまま届く。
/// </summary>
/// <remarks>
/// 使い方：<c>&lt;c:EmptyListHintView Items="{Binding Recordings}" Hint="{x:Static h:EmptyListHints.Recordings}" /&gt;</c>。
/// <see cref="Items"/> を渡さないときは、<see cref="Hint"/> があれば出す（どの案内を出すかを ViewModel が決める画面用）。
/// </remarks>
public sealed class EmptyListHintView : StackPanel
{
    /// <summary>空かどうかを見る一覧</summary>
    public static readonly StyledProperty<IEnumerable?> ItemsProperty =
        AvaloniaProperty.Register<EmptyListHintView, IEnumerable?>(nameof(Items));

    /// <summary>出す案内（null なら出さない）</summary>
    public static readonly StyledProperty<EmptyListHint?> HintProperty =
        AvaloniaProperty.Register<EmptyListHintView, EmptyListHint?>(nameof(Hint));

    /// <summary>ボタンを押したときのコマンド</summary>
    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<EmptyListHintView, ICommand?>(nameof(Command));

    private readonly TextBlock _text;
    private readonly Button _button;
    private INotifyCollectionChanged? _watched;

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
            IsVisible = false,
        };
        Children.Add(_text);
        Children.Add(_button);
        Update();
    }

    /// <summary>空かどうかを見る一覧</summary>
    public IEnumerable? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>出す案内（null なら出さない）</summary>
    public EmptyListHint? Hint
    {
        get => GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <summary>ボタンを押したときのコマンド</summary>
    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <summary>案内を出しているか</summary>
    public bool IsShowing => IsVisible;

    /// <summary>出している文（テスト用）</summary>
    public string MessageText => _text.Text!; // いつも文字列を入れている（案内がなければ空）

    /// <summary>ボタン（テスト用）</summary>
    public Button ActionButton => _button;

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsProperty)
        {
            if (_watched is not null)
            {
                _watched.CollectionChanged -= OnCollectionChanged;
            }

            _watched = change.NewValue as INotifyCollectionChanged;
            if (_watched is not null)
            {
                _watched.CollectionChanged += OnCollectionChanged;
            }

            Update();
        }
        else if (change.Property == HintProperty)
        {
            Update();
        }
        else if (change.Property == CommandProperty)
        {
            _button.Command = change.GetNewValue<ICommand?>();
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Update();

    private void Update()
    {
        EmptyListHint? hint = Hint;
        bool show = EmptyListHints.ShouldShow(EmptyListHints.CountOf(Items), hint?.Message);
        _text.Text = hint?.Message ?? "";
        _button.Content = hint?.ActionLabel;
        _button.IsVisible = show && hint!.ActionLabel is not null; // 出すのは案内があるときだけ
        IsVisible = show;
    }
}
