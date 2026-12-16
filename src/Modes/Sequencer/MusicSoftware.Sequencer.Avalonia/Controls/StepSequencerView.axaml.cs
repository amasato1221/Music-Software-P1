using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>チャンネルラック（ステップ入力）の画面。DataContext は <see cref="SequencerViewModel"/>（WPF 版と同じ操作）。</summary>
public partial class StepSequencerView : UserControl
{
    /// <summary>行の頭（選択の印・ミュート・音量・行き先・名前）の幅</summary>
    public const double HeaderWidth = 334;

    /// <summary>ホイール1目盛りで変える強さ</summary>
    public const int WheelVelocityStep = 8;

    /// <summary>最後の1行を消そうとしたときの知らせ</summary>
    public const string LastRowMessage = "最後の1つのトラックは削除できません。";

    /// <summary>作成する。</summary>
    public StepSequencerView()
    {
        InitializeComponent();
        ShowMessage = message => MessageWindow.ShowAsync(TopLevel.GetTopLevel(this) as Window, "シーケンサー", message, MessageKind.Information);
    }

    /// <summary>最後に出した知らせ（テスト用。知らせを出していなければ null）</summary>
    internal string? LastMessage { get; private set; }

    /// <summary>知らせを出す処理（テストでは画面を出さないものに替える）。</summary>
    internal Func<string, Task> ShowMessage { get; set; }

    /// <summary>最後に開いた「行を追加」のメニュー（テスト用）</summary>
    internal ContextMenu? LastAddRowMenu { get; private set; }

    private SequencerViewModel? ViewModel => DataContext as SequencerViewModel;

    /// <summary>
    /// 再生位置の線の左端（行の頭の幅を含む）。再生していない・見えていない・表示範囲の外・ステップの欄の幅がないときは null。
    /// </summary>
    public static double? PlayheadX(bool playing, bool visible, long tick, long start, long end, double viewportWidth)
    {
        double stepsWidth = viewportWidth - HeaderWidth;
        if (!playing || !visible || tick < start || tick >= end || stepsWidth <= 0)
        {
            return null;
        }

        return HeaderWidth + ((tick - start) / (double)(end - start) * stepsWidth);
    }

    /// <summary>メニューの形から画面のメニュー項目を作る。</summary>
    public static IReadOnlyList<Control> ToMenuItems(IEnumerable<MenuEntry> entries)
    {
        var items = new List<Control>();
        foreach (MenuEntry entry in entries)
        {
            if (entry.IsSeparator)
            {
                items.Add(new Separator());
                continue;
            }

            var item = new MenuItem { Header = entry.Header, IsEnabled = entry.IsEnabled };
            if (entry.Click is { } click)
            {
                item.Click += (_, _) => click();
            }

            if (entry.Children.Count > 0)
            {
                item.ItemsSource = ToMenuItems(entry.Children);
            }

            items.Add(item);
        }

        return items;
    }

    /// <summary>再生位置の線を動かす（シーケンサー画面のタイマーから呼ぶ）。</summary>
    public void UpdatePlayhead()
    {
        SequencerViewModel? vm = ViewModel;
        StepSequencerViewModel? steps = vm?.Steps;
        double? x = vm is null || steps is null
            ? null
            : PlayheadX(vm.IsPlaying, IsEffectivelyVisible, vm.PositionTick, steps.RangeStartTick, steps.RangeEndTick, RowScroller.Viewport.Width);
        if (x is not double left)
        {
            Playhead.IsVisible = false;
            return;
        }

        Canvas.SetLeft(Playhead, left);
        Playhead.Height = Math.Max(0, RowScroller.Bounds.Height);
        Playhead.IsVisible = true;
    }

    /// <summary>「＋ 行を追加」のメニューを開く。</summary>
    internal void OpenAddRowMenu()
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        var menu = new ContextMenu { ItemsSource = ToMenuItems(StepRowMenu.Build(vm)), Placement = PlacementMode.Bottom };
        LastAddRowMenu = menu;
        menu.Open(AddRowButton);
    }

    /// <summary>行（トラック）をピアノロールで開く。</summary>
    internal void OpenRow(StepRowViewModel? row)
    {
        if (ViewModel is { } vm && row is not null)
        {
            vm.OpenInPianoRoll(row.Track);
        }
    }

    /// <summary>行（トラック）を消す。最後の1つは消せないことを知らせる。</summary>
    internal void RemoveRow(StepRowViewModel? row)
    {
        if (ViewModel is not { } vm || row is null)
        {
            return;
        }

        vm.SelectedTrack = row.Track;
        if (!vm.RemoveTrack())
        {
            LastMessage = LastRowMessage;
            _ = ShowMessage(LastRowMessage);
        }
    }

    /// <summary>
    /// マス目の上のホイールで強さを変える。オンのマス目なら変えて true（ラックをスクロールさせない）、
    /// オフのマス目・マス目でないなら何もせず false。
    /// </summary>
    internal static bool WheelStep(object? sender, double deltaY)
    {
        if ((sender as Control)?.DataContext is not StepCellViewModel { IsOn: true } cell)
        {
            return false;
        }

        cell.ChangeVelocity(Math.Sign(deltaY) * WheelVelocityStep);
        return true;
    }

    /// <summary>押された部品の行（部品でない・行でなければ null）。</summary>
    internal static StepRowViewModel? RowOf(object? sender) => (sender as Control)?.DataContext as StepRowViewModel;

    private void OnAddRowClick(object? sender, RoutedEventArgs e) => OpenAddRowMenu();

    private void OnRowNameClick(object? sender, RoutedEventArgs e) => OpenRow(RowOf(sender));

    private void OnMiniNotesReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            OpenRow(RowOf(sender));
        }
    }

    /// <summary>行の名前の右クリック：トラック一覧と同じメニュー（先頭に「ピアノロールで開く」）を出す（Issue #168）。</summary>
    internal void OnRowNameContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (ViewModel is { } vm && sender is Control { DataContext: StepRowViewModel row } control)
        {
            e.Handled = true;
            TrackContextMenu.Open(control, TrackMenu.Build(vm, row.Track, openInPianoRoll: true));
        }
    }

    private void OnStepWheel(object? sender, PointerWheelEventArgs e)
    {
        if (WheelStep(sender, e.Delta.Y))
        {
            e.Handled = true;
        }
    }
}
