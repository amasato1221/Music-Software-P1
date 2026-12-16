using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>ミキサーの画面。DataContext は <see cref="MixerViewModel"/>。</summary>
public partial class MixerView : UserControl
{
    /// <summary>帯1本の幅</summary>
    public const double StripWidth = 118;

    /// <summary>帯1本の余白込みの幅</summary>
    public const double StripOuterWidth = StripWidth + 4;

    /// <summary>作成する。</summary>
    public MixerView()
    {
        InitializeComponent();
        StripsHost.SizeChanged += (_, e) => ApplyStripsWidth(e.NewSize.Width);
    }

    /// <summary>最後に開いた「＋エフェクト」のメニュー（テスト用）</summary>
    internal ContextMenu? LastInsertMenu { get; private set; }

    private MixerViewModel? ViewModel => DataContext as MixerViewModel;

    /// <summary>音量の数値をダブルクリック：数値の入力を始める。</summary>
    private void OnVolumeDoubleTapped(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: MixerStripViewModel strip })
        {
            strip.BeginEditVolumeCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>入力欄が出たら、文字を全部選んでキーを受けられるようにする。</summary>
    private void OnVolumeInputPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && sender is TextBox { IsVisible: true } box)
        {
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                box.Focus();
                box.SelectAll();
            });
        }
    }

    /// <summary>Enter で決める、Esc で取り消す。</summary>
    private void OnVolumeInputKeyDown(object? sender, global::Avalonia.Input.KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: MixerStripViewModel strip })
        {
            return;
        }

        if (e.Key == global::Avalonia.Input.Key.Enter)
        {
            strip.CommitVolumeCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == global::Avalonia.Input.Key.Escape)
        {
            strip.CancelEditVolumeCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>入力欄から出たら、入力した数値で決める（読めない数値なら取り消す）。</summary>
    private void OnVolumeInputLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: MixerStripViewModel strip } && !strip.CommitVolumeInput())
        {
            strip.IsEditingVolume = false;
        }
    }

    /// <summary>幅に入る帯の数（1以上）。横スクロールの代わりにページで切り替える。</summary>
    public static int StripsPerPage(double width) => Math.Max(1, (int)(width / StripOuterWidth));

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ApplyStripsWidth(StripsHost.Bounds.Width);
    }

    /// <summary>帯を並べる欄の幅から、1ページの帯の数を決める。</summary>
    internal void ApplyStripsWidth(double width)
    {
        if (ViewModel is { } vm && width > 0)
        {
            vm.StripsPerPage = StripsPerPage(width);
        }
    }

    /// <summary>名前の帯の右クリック：トラックの帯ならトラック一覧と同じメニューを出す（Issue #168）。</summary>
    internal void OnStripNameContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Control { DataContext: MixerStripViewModel { IsTrack: true } strip } control)
        {
            e.Handled = true;
            TrackContextMenu.Open(control, strip.BuildTrackMenu());
        }
    }

    /// <summary>帯の「＋エフェクト」のメニューを開く。</summary>
    internal void OpenInsertMenu(Control target, MixerStripViewModel strip)
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        var menu = new ContextMenu { ItemsSource = StepSequencerView.ToMenuItems(MixerInsertMenu.Build(vm, strip)) };
        LastInsertMenu = menu;
        menu.Open(target);
    }

    /// <summary>帯の「＋エフェクト」を押した（帯の部品からだけメニューを開く）。</summary>
    internal void OnAddInsertClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MixerStripViewModel strip } button)
        {
            OpenInsertMenu(button, strip);
        }
    }
}
