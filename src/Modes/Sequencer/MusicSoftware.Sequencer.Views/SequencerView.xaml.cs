using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.Views.Controls;

namespace MusicSoftware.Sequencer.Views;

/// <summary>シーケンサー画面。再生位置の表示はタイマーで更新する。</summary>
public partial class SequencerView : UserControl
{
    private readonly DispatcherTimer _timer;

    // 全画面にする前のトラック一覧の幅（区切りで幅を変えていた場合も元に戻すため）
    private GridLength _trackWidth;
    private double _trackMinWidth;
    private bool _chromeHidden;

    /// <summary>作成する。</summary>
    public SequencerView(SequencerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        ViewModel = viewModel;

        // 曲ファイル（.msproj）は開き、音声ファイルは音声トラックとして追加する
        MusicSoftware.Shared.Wpf.Controls.FileDrop.Attach(this, files => viewModel.DropFiles(files));
        viewModel.ExportDialogHandler = dialog => new ExportWindow(dialog) { Owner = Window.GetWindow(this) }.ShowDialog() == true;
        viewModel.RelinkDialogHandler = dialog => new RelinkWindow(dialog) { Owner = Window.GetWindow(this) }.ShowDialog() == true;
        viewModel.TimeChangeDialogHandler = dialog => new TimeChangeWindow(dialog) { Owner = Window.GetWindow(this) }.ShowDialog() == true;

        // D-14 マーカーの名前（Issue #163）
        viewModel.MarkerNameHandler = name => MarkerNameWindow.Ask(Window.GetWindow(this), name);

        // 再生位置の表示を 1秒に30回更新する
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => OnTick();
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
        Roll.ViewChanged += (_, _) => UpdateScrollBars();
        Roll.SizeChanged += (_, _) => UpdateScrollBars();
        ArrangeView.ViewChanged += (_, _) => UpdateArrangeScrollBars();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SequencerViewModel.IsFullScreen))
            {
                ApplyFullScreen(viewModel.IsFullScreen);
            }
            else if (e.PropertyName == nameof(SequencerViewModel.IsAudioTrackSelected))
            {
                ApplyAudioLane(viewModel.IsAudioTrackSelected);
            }
            else if (e.PropertyName == nameof(SequencerViewModel.ShowRackBelowRoll))
            {
                ApplyRack();
            }
        };
        ApplyAudioLane(viewModel.IsAudioTrackSelected);
        ApplyRack();

        // トラックの右クリックメニュー（チャンネルラック・ミキサーからも）の「設定…」
        viewModel.TrackSettingsRequested += (_, track) => OpenTrackSettings(track);
    }

    /// <summary>画面の状態</summary>
    public SequencerViewModel ViewModel { get; }

    private void OnTick()
    {
        bool wasPlaying = ViewModel.IsPlaying;
        ViewModel.RefreshPosition();
        StepsView.UpdatePlayhead();
        RackBelow.UpdatePlayhead();
        ViewModel.UpdateMixerMeters();
        if (ViewModel.IsPlaying && ViewModel.IsArrangeView)
        {
            ArrangeView.FollowPlayhead(ViewModel.PositionTick);
        }
        else if (wasPlaying)
        {
            ArrangeView.InvalidateVisual();
        }

        if (ViewModel.IsPlaying)
        {
            Roll.FollowPlayhead(ViewModel.PositionTick);
            FollowScore(ViewModel.PositionTick);
            Lanes.InvalidateVisual();
            AudioLane.InvalidateVisual();
        }
        else if (wasPlaying)
        {
            Roll.InvalidateVisual();
            AudioLane.InvalidateVisual();
            ScoreCanvas.Playhead = null;
            Lanes.InvalidateVisual();
        }
    }

    // ピアノロールの下のチャンネルラック：表示するときは保存した高さ、隠すときは仕切りごと畳む
    private void ApplyRack()
    {
        bool show = ViewModel.ShowRackBelowRoll;
        RackRow.Height = new GridLength(show ? ViewModel.RackHeight : 0);
        RackSplitterRow.Height = new GridLength(show ? 4 : 0);
        RackBelow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        RackSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    // 仕切りを動かし終えたら、チャンネルラックの高さを設定に残す
    private void OnRackSplitterDragCompleted(object sender, DragCompletedEventArgs e) => ViewModel.RackHeight = RackRow.ActualHeight;

    // 音声トラックのときは波形の欄を出す。ピアノロールは横スクロールバーの計算に大きさを使うので、畳まずに隠す
    private void ApplyAudioLane(bool audio)
    {
        Roll.Visibility = audio ? Visibility.Hidden : Visibility.Visible;
        VerticalBar.Visibility = audio ? Visibility.Hidden : Visibility.Visible;
        AudioLane.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
        AudioLane.InvalidateVisual();
    }

    // 再生中は、再生位置の段が見えるように縦にスクロールする
    private void FollowScore(long tick)
    {
        if (!ViewModel.IsScoreVisible)
        {
            return;
        }

        ScoreCanvas.Playhead = tick;
        if (ScoreCanvas.SystemBoundsAt(tick) is (double top, double height)
            && (top < ScoreScroll.VerticalOffset || top + height > ScoreScroll.VerticalOffset + ScoreScroll.ViewportHeight))
        {
            ScoreScroll.ScrollToVerticalOffset(top);
        }
    }

    /// <summary>
    /// 全画面表示のときは、上の操作の帯（1・2段目）・入力補助のつまみ・トラック一覧を隠し、打ち込み欄を広げる。
    /// 細い帯（FullScreenBar）の表示はバインディングで切り替える。
    /// </summary>
    private void ApplyFullScreen(bool fullScreen)
    {
        if (fullScreen == _chromeHidden)
        {
            return;
        }

        _chromeHidden = fullScreen;
        Visibility chrome = fullScreen ? Visibility.Collapsed : Visibility.Visible;
        // 入力補助パネルは IsAssistPanelVisible のバインディングで隠れる（全画面中は出さない）
        MainToolbar.Visibility = chrome;
        AssistPanelToggle.Visibility = chrome;
        TrackPanel.Visibility = chrome;
        TrackSplitter.Visibility = chrome;
        if (fullScreen)
        {
            _trackWidth = TrackColumn.Width;
            _trackMinWidth = TrackColumn.MinWidth;
            TrackColumn.MinWidth = 0;
            TrackColumn.Width = new GridLength(0);
            SplitterColumn.Width = new GridLength(0);
        }
        else
        {
            TrackColumn.MinWidth = _trackMinWidth;
            TrackColumn.Width = _trackWidth;
            SplitterColumn.Width = new GridLength(4);
        }

        // 欄の大きさが変わった後にスクロールバーの範囲を合わせ直す
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateScrollBars));
    }

    private void OnPrintScore(object sender, RoutedEventArgs e) => ScorePrinter.Print(ViewModel);

    private void OnExportScorePdf(object sender, RoutedEventArgs e) => ScorePdfExporter.Export(ViewModel);

    /// <summary>
    /// 「ファイル ▾」「編集 ▾」ボタン：押したボタンの真下に、そのボタンの項目の一覧（ContextMenu）を開く。
    /// </summary>
    /// <summary>「マーカー ▾」：マーカーの一覧を開く（選ぶと再生位置をそこへ移す。Issue #163）。</summary>
    private void OnMarkerMenuClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = MarkerMenuButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (object item in PianoRollControl.ToMenuItems(ViewModel.MarkerMenu()))
        {
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    private void OnDropDownClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private void UpdateScrollBars()
    {
        PianoRollViewModel roll = ViewModel.PianoRoll;
        double visibleTicks = Roll.NotesWidth / roll.PixelsPerTick;
        HorizontalBar.Minimum = 0;
        HorizontalBar.Maximum = Math.Max(0, roll.ContentTicks - visibleTicks);
        HorizontalBar.ViewportSize = visibleTicks;
        HorizontalBar.LargeChange = visibleTicks * 0.9;
        HorizontalBar.SmallChange = visibleTicks / 16;
        HorizontalBar.Value = roll.ScrollTick;

        // 縦は「いちばん上のノート」を 127 から引いた値で表す（下へ行くほど大きい）
        double rows = Roll.NotesHeight / roll.NoteHeight;
        VerticalBar.Minimum = 0;
        VerticalBar.Maximum = Math.Max(0, 128 - rows);
        VerticalBar.ViewportSize = rows;
        VerticalBar.LargeChange = Math.Max(1, rows - 2);
        VerticalBar.SmallChange = 1;
        VerticalBar.Value = 127 - roll.TopNote;
    }

    // アレンジ画面のスクロールバー（横はティック、縦は行の欄のピクセル）
    private void UpdateArrangeScrollBars()
    {
        ArrangeViewModel arrange = ViewModel.Arrange;
        double visible = arrange.VisibleTicks;
        ArrangeHorizontalBar.Minimum = 0;
        ArrangeHorizontalBar.Maximum = arrange.MaxScrollTick;
        ArrangeHorizontalBar.ViewportSize = visible;
        ArrangeHorizontalBar.LargeChange = visible * 0.9;
        ArrangeHorizontalBar.SmallChange = visible / 16;
        ArrangeHorizontalBar.Value = arrange.ScrollTick;
        ArrangeVerticalBar.Minimum = 0;
        ArrangeVerticalBar.Maximum = arrange.MaxTopOffset;
        ArrangeVerticalBar.ViewportSize = arrange.RowsHeight;
        ArrangeVerticalBar.LargeChange = Math.Max(ArrangeViewModel.RowHeight, arrange.RowsHeight - ArrangeViewModel.RowHeight);
        ArrangeVerticalBar.SmallChange = ArrangeViewModel.RowHeight;
        ArrangeVerticalBar.Value = arrange.TopOffset;
    }

    private void OnArrangeHorizontalScroll(object sender, ScrollEventArgs e) => ViewModel.Arrange.ScrollTick = e.NewValue;

    private void OnArrangeVerticalScroll(object sender, ScrollEventArgs e) => ViewModel.Arrange.TopOffset = e.NewValue;

    private void OnHorizontalScroll(object sender, ScrollEventArgs e) => ViewModel.PianoRoll.ScrollTick = e.NewValue;

    private void OnZoomOutClick(object sender, RoutedEventArgs e) => Roll.ZoomOut();

    private void OnZoomInClick(object sender, RoutedEventArgs e) => Roll.ZoomIn();

    private void OnShowAllClick(object sender, RoutedEventArgs e) => Roll.ShowAll();

    private void OnVerticalScroll(object sender, ScrollEventArgs e) => ViewModel.PianoRoll.TopNote = 127 - (int)Math.Round(e.NewValue);

    private void OnTrackDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // 名前を変えている欄の中のダブルクリック（文字の選択）では開かない
        if (ViewModel.SelectedTrack is not { } track || e.OriginalSource is DependencyObject source && FindParent<TextBox>(source) is not null)
        {
            return;
        }

        OpenTrackSettings(track);
    }

    /// <summary>D-06 トラック設定を開き、OK なら反映する。</summary>
    private void OpenTrackSettings(TrackViewModel track)
    {
        // D-06 トラック設定
        var dialog = new TrackSettingsWindow(track.Name, track.Model.InstrumentPreset, track.IsDrum, ViewModel.GetPresetNames(track))
        {
            Owner = Window.GetWindow(this),
        };
        if (dialog.ShowDialog() == true)
        {
            ViewModel.ApplyTrackSettings(track, dialog.TrackName, dialog.Preset, dialog.IsDrum);
        }
    }
    /// <summary>トラック一覧の行の右クリック：その行を選んでメニューを出す（Issue #168）。</summary>
    private void OnTrackRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TrackViewModel track } element)
        {
            e.Handled = true;
            ViewModel.SelectedTrack = track;
            TrackContextMenu.Open(element, TrackMenu.Build(ViewModel, track));
        }
    }

    /// <summary>F2：選んでいるトラックの名前をその場で変える。</summary>
    private void OnTrackListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F2 && ViewModel.SelectedTrack is { IsRenaming: false } track)
        {
            e.Handled = true;
            ViewModel.BeginRenameTrack(track);
        }
    }

    /// <summary>名前の欄が出たら、文字を全部選んで入力できるようにする。</summary>
    private void OnRenameBoxVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox { IsVisible: true } box)
        {
            Dispatcher.BeginInvoke(() =>
            {
                box.Focus();
                box.SelectAll();
            }, DispatcherPriority.Input);
        }
    }

    /// <summary>名前の欄：Enter で決める、Esc でやめる。</summary>
    private void OnRenameBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: TrackViewModel track })
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ViewModel.CommitRenameTrack(track);
            TrackList.Focus();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            track.CancelRename();
            TrackList.Focus();
        }
    }

    /// <summary>名前の欄から離れたら決める。</summary>
    private void OnRenameBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: TrackViewModel track })
        {
            ViewModel.CommitRenameTrack(track);
        }
    }

    private TrackViewModel? _dragTrack;

    /// <summary>番号の色帯を押した：並べ替えのドラッグを始める。</summary>
    private void OnTrackHandleDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TrackViewModel track } element && e.ClickCount == 1)
        {
            _dragTrack = track;
            ViewModel.SelectedTrack = track;
            element.CaptureMouse();
            e.Handled = true;
        }
    }

    /// <summary>番号の色帯を離した：離した位置の行へ動かす。</summary>
    private void OnTrackHandleUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            element.ReleaseMouseCapture();
        }

        if (_dragTrack is not { } track)
        {
            return;
        }

        _dragTrack = null;
        e.Handled = true;
        int to = TrackIndexAt(e.GetPosition(TrackList));
        if (to >= 0)
        {
            ViewModel.MoveTrackTo(track, to);
        }
    }

    /// <summary>トラック一覧の位置にある行の番号（上より上は先頭、下より下は最後、一覧の外は -1）。</summary>
    private int TrackIndexAt(Point point)
    {
        if (point.X < 0 || point.X > TrackList.ActualWidth)
        {
            return -1;
        }

        for (int i = 0; i < TrackList.Items.Count; i++)
        {
            if (TrackList.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement item && item.IsVisible)
            {
                Point top = item.TranslatePoint(new Point(0, 0), TrackList);
                if (point.Y < top.Y + item.ActualHeight)
                {
                    return i;
                }
            }
        }

        return TrackList.Items.Count - 1;
    }

    private static T? FindParent<T>(DependencyObject? element)
        where T : DependencyObject
    {
        while (element is not null and not T)
        {
            element = element is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }

        return element as T;
    }
}
