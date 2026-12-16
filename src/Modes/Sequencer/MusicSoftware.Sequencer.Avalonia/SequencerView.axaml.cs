using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.Sequencer.Avalonia;

/// <summary>縦・横のスクロールバーの範囲（ピアノロールの表示から求める）。</summary>
/// <param name="Maximum">最大値</param>
/// <param name="ViewportSize">見えている量</param>
/// <param name="LargeChange">ページ送りの量</param>
/// <param name="SmallChange">矢印の量</param>
/// <param name="Value">今の位置</param>
public readonly record struct ScrollRange(double Maximum, double ViewportSize, double LargeChange, double SmallChange, double Value);

/// <summary>シーケンサー画面（Avalonia 版）。再生位置の表示はタイマーで更新する。</summary>
public partial class SequencerView : UserControl
{
    /// <summary>トラック一覧の幅（初め）</summary>
    public const double TrackPanelWidth = 220;

    /// <summary>トラック一覧の最小の幅</summary>
    public const double TrackPanelMinWidth = 160;

    /// <summary>区切りの幅</summary>
    public const double SplitterWidth = 4;

    private readonly DispatcherTimer _timer;

    // 全画面にする前のトラック一覧の幅（区切りで幅を変えていた場合も元に戻すため）
    private GridLength _trackWidth = new(TrackPanelWidth);
    private bool _chromeHidden;
    private bool _updatingBars;

    /// <summary>デザイナー用（使わない）。</summary>
    public SequencerView()
    {
        InitializeComponent();
        _timer = new DispatcherTimer();
        ViewModel = null!;
    }

    /// <summary>作成する。</summary>
    public SequencerView(SequencerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        RollGrid.ColumnDefinitions[0].MinWidth = TrackPanelMinWidth;
        DataContext = viewModel;
        ViewModel = viewModel;

        // 曲ファイル（.msproj）は開き、音声ファイルは音声トラックとして追加する
        MusicSoftware.Shared.Avalonia.Input.FileDrop.Attach(this, files => viewModel.DropFiles(files));
        ShowTrackSettings = dialog => TopLevel.GetTopLevel(this) is Window owner ? dialog.ShowDialog<bool>(owner) : Task.FromResult(false);
        ShowExport = dialog => TopLevel.GetTopLevel(this) is Window owner ? dialog.ShowDialog<bool>(owner) : Task.FromResult(false);
        ShowRelink = dialog => TopLevel.GetTopLevel(this) is Window owner ? dialog.ShowDialog<bool>(owner) : Task.FromResult(false);
        ShowTimeChange = dialog => TopLevel.GetTopLevel(this) is Window owner ? dialog.ShowDialog<bool>(owner) : Task.FromResult(false);

        // トラックの右クリックメニュー（チャンネルラック・ミキサーからも）の「設定…」
        viewModel.TrackSettingsRequested += (_, track) => _ = OpenTrackSettingsAsync(track);

        // D-08 書き出し（ロジックは同期で結果を待つので、ダイアログが閉じるまで画面の処理を回して待つ）
        viewModel.ExportDialogHandler = dialog => ModalRunner.Run(() => ShowExport(new ExportWindow(dialog, viewModel.Mp3Encoder.IsAvailable)));

        // D-12 ファイルの探し直し（Issue #109。書き出しと同じく、閉じるまで画面の処理を回して待つ）
        viewModel.RelinkDialogHandler = dialog => ModalRunner.Run(() => ShowRelink(new RelinkWindow(dialog)));

        // D-13 テンポ・拍子の変化（Issue #164。閉じるまで画面の処理を回して待つ）
        viewModel.TimeChangeDialogHandler = dialog => ModalRunner.Run(() => ShowTimeChange(new TimeChangeWindow(dialog)));

        // D-14 マーカーの名前（Issue #163。閉じるまで画面の処理を回して待つ）
        ShowMarkerName = dialog => TopLevel.GetTopLevel(this) is Window owner ? dialog.ShowDialog<bool>(owner) : Task.FromResult(false);
        viewModel.MarkerNameHandler = name =>
        {
            var dialog = new MarkerNameWindow(name);
            return ModalRunner.Run(() => ShowMarkerName(dialog)) ? dialog.EnteredName : null;
        };
        MarkerMenuButton.Click += (_, _) => OpenMarkerMenu();

        // 再生位置の表示を 1秒に30回更新する
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => OnTick());
        _timer.Stop();
        AttachedToVisualTree += (_, _) => _timer.Start();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
        Roll.ViewChanged += (_, _) => UpdateScrollBars();
        HorizontalBar.ValueChanged += (_, e) => OnHorizontalScroll(e.NewValue);
        ZoomOutButton.Click += (_, _) => Roll.ZoomOut();
        ZoomInButton.Click += (_, _) => Roll.ZoomIn();
        ShowAllButton.Click += (_, _) => Roll.ShowAll();
        VerticalBar.ValueChanged += (_, e) => OnVerticalScroll(e.NewValue);
        ArrangeView.ViewChanged += (_, _) => UpdateArrangeScrollBars();
        ArrangeHorizontalBar.ValueChanged += (_, e) => OnArrangeScroll(e.NewValue, horizontal: true);
        ArrangeVerticalBar.ValueChanged += (_, e) => OnArrangeScroll(e.NewValue, horizontal: false);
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
    }

    /// <summary>画面の状態</summary>
    public SequencerViewModel ViewModel { get; }

    /// <summary>トラック設定を出して OK かどうかを返す処理（テストでは画面を出さないものに替える）。</summary>
    internal Func<TrackSettingsWindow, Task<bool>> ShowTrackSettings { get; set; } = _ => Task.FromResult(false);

    /// <summary>書き出しダイアログを出して OK かどうかを返す処理（テストでは画面を出さないものに替える）。</summary>
    internal Func<ExportWindow, Task<bool>> ShowExport { get; set; } = _ => Task.FromResult(false);

    /// <summary>ファイルの探し直しを出して反映かどうかを返す処理（テストでは画面を出さないものに替える）。</summary>
    internal Func<RelinkWindow, Task<bool>> ShowRelink { get; set; } = _ => Task.FromResult(false);

    /// <summary>テンポ・拍子の変化を出して OK かどうかを返す処理（テストでは画面を出さないものに替える）。</summary>
    internal Func<TimeChangeWindow, Task<bool>> ShowTimeChange { get; set; } = _ => Task.FromResult(false);

    /// <summary>マーカーの名前を出して OK かどうかを返す処理（テストでは画面を出さないものに替える）。</summary>
    internal Func<MarkerNameWindow, Task<bool>> ShowMarkerName { get; set; } = _ => Task.FromResult(false);

    /// <summary>最後に開いた「マーカー ▾」のメニュー（テスト用）</summary>
    internal ContextMenu? LastMarkerMenu { get; private set; }

    /// <summary>「マーカー ▾」：マーカーの一覧を開く（選ぶと再生位置をそこへ移す。Issue #163）。</summary>
    internal void OpenMarkerMenu()
    {
        LastMarkerMenu = new ContextMenu { ItemsSource = PianoRollControl.ToMenuItems(ViewModel.MarkerMenu()), Placement = PlacementMode.Bottom };
        LastMarkerMenu.Open(MarkerMenuButton);
    }

    /// <summary>ファイルの保存先を選ぶ・知らせを出すダイアログ（楽譜の PDF の書き出しで使う。モードの作成時に入れる）</summary>
    public IDialogService? Dialogs { get; set; }

    /// <summary>書き出した PDF の場所を開くための OS の部品</summary>
    public IDesktopShell Shell { get; set; } = UnsupportedDesktopShell.Instance;

    /// <summary>再生位置のタイマーが動いているか（テスト用）</summary>
    internal bool IsTimerRunning => _timer.IsEnabled;

    /// <summary>
    /// 横のスクロールバーの範囲。見えている tick 数は欄の幅÷拡大率。最大は内容の長さから見えている分を引いたもの（0 未満にしない）。
    /// </summary>
    public static ScrollRange HorizontalRange(double notesWidth, double pixelsPerTick, double contentTicks, double scrollTick)
    {
        double visible = notesWidth / pixelsPerTick;
        return new ScrollRange(Math.Max(0, contentTicks - visible), visible, visible * 0.9, visible / 16, scrollTick);
    }

    /// <summary>
    /// 縦のスクロールバーの範囲。値は「いちばん上のノート」を 127 から引いたもの（下へ行くほど大きい）。
    /// ページ送りは見えている段数から 2 を引いた数（最低 1）。
    /// </summary>
    public static ScrollRange VerticalRange(double notesHeight, double noteHeight, int topNote)
    {
        double rows = notesHeight / noteHeight;
        return new ScrollRange(Math.Max(0, 128 - rows), rows, Math.Max(1, rows - 2), 1, 127 - topNote);
    }

    /// <summary>縦のスクロールバーの値を「いちばん上のノート」にする。</summary>
    public static int TopNoteFromScroll(double value) => 127 - (int)Math.Round(value);

    /// <summary>ピアノロールの下のチャンネルラック：表示するときは保存した高さ、隠すときは仕切りごと畳む。</summary>
    internal void ApplyRack()
    {
        bool show = ViewModel.ShowRackBelowRoll;
        RollArea.RowDefinitions[2].Height = new GridLength(show ? ViewModel.RackHeight : 0);
        RollArea.RowDefinitions[1].Height = new GridLength(show ? 4 : 0);
        RackBelow.IsVisible = show;
        RackSplitter.IsVisible = show;
    }

    /// <summary>仕切りを動かし終えたら、チャンネルラックの高さを設定に残す。</summary>
    internal void SaveRackHeight() => ViewModel.RackHeight = RackBelow.Bounds.Height + RackBelow.Margin.Top;

    private void OnRackSplitterDragCompleted(object? sender, VectorEventArgs e) => SaveRackHeight();

    /// <summary>トラックの設定を開き、OK なら反映する。トラックがなければ何もしない。</summary>
    internal async Task<bool> OpenTrackSettingsAsync(TrackViewModel? track)
    {
        if (track is null)
        {
            return false;
        }

        // D-06 トラック設定
        var dialog = new TrackSettingsWindow(track.Name, track.Model.InstrumentPreset, track.IsDrum, ViewModel.GetPresetNames(track));
        if (!await ShowTrackSettings(dialog))
        {
            return false;
        }

        ViewModel.ApplyTrackSettings(track, dialog.TrackName, dialog.Preset, dialog.IsDrum);
        return true;
    }

    /// <summary>再生位置の表示を進める（タイマーから呼ぶ。テストからも呼ぶ）。</summary>
    internal void OnTick()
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

    /// <summary>
    /// 再生位置の段が見えるようにする縦スクロールの位置。段が見えている範囲からはみ出すなら段の上端、見えている（または段がない）なら null。
    /// </summary>
    public static double? ScoreScrollTarget((double Top, double Height)? system, double offset, double viewportHeight) =>
        system is (double top, double height) && (top < offset || top + height > offset + viewportHeight) ? top : null;

    /// <summary>楽譜の PDF の題名（曲名とトラック名。トラックがなければ曲名だけ）。</summary>
    public static string PdfHeading(string title, TrackViewModel? track) => ScorePdfExporter.TitleOf(title, track?.Name);

    /// <summary>楽譜の PDF の既定のファイル名（題名の「*」を除く）。</summary>
    public static string PdfFileName(string title) => title.TrimEnd(' ', '*') + ".pdf";

    /// <summary>
    /// 楽譜を PDF に書き出す（保存先を選ぶ → 書き出す → 場所を開くか聞く）。書き出したら true。
    /// ダイアログがない・選ばなかった・書き出す譜面がない・書けなかったときは false。
    /// </summary>
    internal bool ExportScorePdf()
    {
        if (Dialogs is not { } dialogs)
        {
            return false;
        }

        const string Title = "楽譜を PDF に書き出す";
        string heading = PdfHeading(ViewModel.Title, ViewModel.SelectedTrack);
        if (ScorePdfExporter.CreatePages(ViewModel.Score, heading, ScorePdfExporter.A4) is null)
        {
            dialogs.ShowError(Title, "書き出す譜面がありません。音のあるトラックを選んでください。");
            return false;
        }

        string? path = dialogs.SaveFile(Title, ScorePdfExporter.Filter, PdfFileName(ViewModel.Title));
        if (path is null)
        {
            return false;
        }

        int pages;
        try
        {
            using FileStream stream = File.Create(path);
            pages = ScorePdfExporter.Export(ViewModel.Score, heading, stream, ScorePdfExporter.A4);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            dialogs.ShowError(Title, "PDF に書き出せませんでした。", ex);
            return false;
        }

        if (dialogs.Confirm(Title, $"PDF に書き出しました（{pages} ページ）。印刷は PDF を開いて行ってください。\n\nファイルの場所を開きますか？"))
        {
            Shell.Reveal(path);
        }

        return true;
    }

    /// <summary>スクロールバーの範囲をピアノロールに合わせる。</summary>
    internal void UpdateScrollBars()
    {
        PianoRollViewModel roll = ViewModel.PianoRoll;
        _updatingBars = true;
        try
        {
            Apply(HorizontalBar, HorizontalRange(Roll.NotesWidth, roll.PixelsPerTick, roll.ContentTicks, roll.ScrollTick));
            Apply(VerticalBar, VerticalRange(Roll.NotesHeight, roll.NoteHeight, roll.TopNote));
        }
        finally
        {
            _updatingBars = false;
        }
    }

    private static void Apply(ScrollBar bar, ScrollRange range)
    {
        bar.Minimum = 0;
        bar.Maximum = range.Maximum;
        bar.ViewportSize = range.ViewportSize;
        bar.LargeChange = range.LargeChange;
        bar.SmallChange = range.SmallChange;
        bar.Value = range.Value;
    }

    /// <summary>
    /// アレンジ画面の横のスクロールバーの範囲（単位はティック。最大は内容の長さから見えている分を引いたもの）。
    /// </summary>
    public static ScrollRange ArrangeHorizontalRange(ArrangeViewModel arrange)
    {
        ArgumentNullException.ThrowIfNull(arrange);
        double visible = arrange.VisibleTicks;
        return new ScrollRange(arrange.MaxScrollTick, visible, visible * 0.9, visible / 16, arrange.ScrollTick);
    }

    /// <summary>
    /// アレンジ画面の縦のスクロールバーの範囲（単位は行の欄のピクセル。ページ送りは見えている高さから 1 行引いたもの、最低 1 行）。
    /// </summary>
    public static ScrollRange ArrangeVerticalRange(ArrangeViewModel arrange)
    {
        ArgumentNullException.ThrowIfNull(arrange);
        double row = ArrangeViewModel.RowHeight;
        return new ScrollRange(arrange.MaxTopOffset, arrange.RowsHeight, Math.Max(row, arrange.RowsHeight - row), row, arrange.TopOffset);
    }

    /// <summary>アレンジ画面のスクロールバーの範囲を合わせる。</summary>
    internal void UpdateArrangeScrollBars()
    {
        _updatingBars = true;
        try
        {
            Apply(ArrangeHorizontalBar, ArrangeHorizontalRange(ViewModel.Arrange));
            Apply(ArrangeVerticalBar, ArrangeVerticalRange(ViewModel.Arrange));
        }
        finally
        {
            _updatingBars = false;
        }
    }

    private void OnArrangeScroll(double value, bool horizontal)
    {
        if (_updatingBars)
        {
            return;
        }

        if (horizontal)
        {
            ViewModel.Arrange.ScrollTick = value;
        }
        else
        {
            ViewModel.Arrange.TopOffset = value;
        }
    }

    private void OnHorizontalScroll(double value)
    {
        if (!_updatingBars)
        {
            ViewModel.PianoRoll.ScrollTick = value;
        }
    }

    private void OnVerticalScroll(double value)
    {
        if (!_updatingBars)
        {
            ViewModel.PianoRoll.TopNote = TopNoteFromScroll(value);
        }
    }

    // 再生中は、再生位置の段が見えるように縦にスクロールする
    private void FollowScore(long tick)
    {
        if (!ViewModel.IsScoreVisible)
        {
            return;
        }

        ScoreCanvas.Playhead = tick;
        if (ScoreScrollTarget(ScoreCanvas.SystemBoundsAt(tick), ScoreScroll.Offset.Y, ScoreScroll.Viewport.Height) is double top)
        {
            ScoreScroll.Offset = new Vector(ScoreScroll.Offset.X, top);
        }
    }

    private void OnExportPdf(object? sender, RoutedEventArgs e) => ExportScorePdf();

    // 音声トラックのときは波形の欄を出す。ピアノロールは横スクロールバーの計算に大きさを使うので、畳まずに見えなくする
    private void ApplyAudioLane(bool audio)
    {
        Roll.Opacity = audio ? 0 : 1;
        Roll.IsHitTestVisible = !audio;
        VerticalBar.Opacity = audio ? 0 : 1;
        VerticalBar.IsHitTestVisible = !audio;
        AudioLane.IsVisible = audio;
        AudioLane.InvalidateVisual();
    }

    /// <summary>
    /// 全画面表示のときは、上の操作の帯（1・2段目）・入力補助のつまみ・トラック一覧を隠し、打ち込み欄を広げる。
    /// 細い帯（FullScreenBar）の表示はバインディングで切り替える。
    /// </summary>
    internal void ApplyFullScreen(bool fullScreen)
    {
        if (fullScreen == _chromeHidden)
        {
            return;
        }

        _chromeHidden = fullScreen;
        bool chrome = !fullScreen;
        // 入力補助パネルは IsAssistPanelVisible のバインディングで隠れる（全画面中は出さない）
        MainToolbar.IsVisible = chrome;
        AssistPanelToggle.IsVisible = chrome;
        TrackPanel.IsVisible = chrome;
        TrackSplitter.IsVisible = chrome;
        ColumnDefinition track = RollGrid.ColumnDefinitions[0];
        ColumnDefinition splitter = RollGrid.ColumnDefinitions[1];
        if (fullScreen)
        {
            _trackWidth = track.Width;
            track.MinWidth = 0;
            track.Width = new GridLength(0);
            splitter.Width = new GridLength(0);
        }
        else
        {
            track.MinWidth = TrackPanelMinWidth;
            track.Width = _trackWidth;
            splitter.Width = new GridLength(SplitterWidth);
        }

        // 欄の大きさが変わった後にスクロールバーの範囲を合わせ直す
        Dispatcher.UIThread.Post(UpdateScrollBars, DispatcherPriority.Loaded);
    }

    internal void OnTrackDoubleTapped(object? sender, TappedEventArgs e)
    {
        // 名前を変えている欄の中のダブルクリック（文字の選択）では開かない
        if (e.Source is Visual source && source.FindAncestorOfType<TextBox>(includeSelf: true) is not null)
        {
            return;
        }

        _ = OpenTrackSettingsAsync(ViewModel.SelectedTrack);
    }

    /// <summary>トラック一覧の行の右クリック：その行を選んでメニューを出す（Issue #168）。</summary>
    internal void OnTrackContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Control { DataContext: TrackViewModel track } control)
        {
            e.Handled = true;
            ViewModel.SelectedTrack = track;
            TrackContextMenu.Open(control, TrackMenu.Build(ViewModel, track));
        }
    }

    /// <summary>F2：選んでいるトラックの名前をその場で変える。</summary>
    internal void OnTrackListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F2 && ViewModel.SelectedTrack is { IsRenaming: false } track)
        {
            e.Handled = true;
            ViewModel.BeginRenameTrack(track);
        }
    }

    /// <summary>名前の欄：出たら文字を全部選んで入力できるようにする。</summary>
    private void OnRenameBoxLoaded(object? sender, RoutedEventArgs e)
    {
        // 一覧の行の入力欄だけにつないでいる
        var box = (TextBox)sender!;
        box.PropertyChanged += (_, args) =>
        {
            if (args.Property == IsVisibleProperty && box.IsVisible)
            {
                FocusRenameBox(box);
            }
        };
        if (box.IsVisible)
        {
            FocusRenameBox(box);
        }
    }

    private static void FocusRenameBox(TextBox box) => Dispatcher.UIThread.Post(() =>
    {
        box.Focus();
        box.SelectAll();
    }, DispatcherPriority.Input);

    /// <summary>名前の欄：Enter で決める、Esc でやめる。</summary>
    internal void OnRenameBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control { DataContext: TrackViewModel track })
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
    internal void OnRenameBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TrackViewModel track })
        {
            ViewModel.CommitRenameTrack(track);
        }
    }

    private TrackViewModel? _dragTrack;

    /// <summary>番号の色帯を押した：並べ替えのドラッグを始める。</summary>
    private void OnTrackHandlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: TrackViewModel track } control && e.GetCurrentPoint(control).Properties.IsLeftButtonPressed && e.ClickCount == 1)
        {
            BeginTrackDrag(track);
            e.Pointer.Capture(control);
            e.Handled = true;
        }
    }

    /// <summary>番号の色帯を離した：離した位置の行へ動かす。</summary>
    private void OnTrackHandleReleased(object? sender, PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);
        e.Handled |= EndTrackDrag(e.GetPosition(TrackList).Y);
    }

    /// <summary>並べ替えのドラッグを始める（そのトラックを選ぶ）。</summary>
    internal void BeginTrackDrag(TrackViewModel track)
    {
        _dragTrack = track;
        ViewModel.SelectedTrack = track;
    }

    /// <summary>並べ替えのドラッグを終え、一覧の上の位置 <paramref name="y"/> にある行へ動かす。ドラッグ中でなければ false。</summary>
    internal bool EndTrackDrag(double y)
    {
        if (_dragTrack is not { } track)
        {
            return false;
        }

        _dragTrack = null;
        ViewModel.MoveTrackTo(track, TrackIndexAt(y));
        return true;
    }

    /// <summary>トラック一覧の上下の位置にある行の番号（最初の行より上は先頭、最後の行より下は最後）。</summary>
    internal int TrackIndexAt(double y)
    {
        int count = TrackList.ItemCount;
        for (int i = 0; i < count; i++)
        {
            // 画面の外の行は部品がない（作られていない）ので飛ばす
            if (TrackList.ContainerFromIndex(i) is { } item && item.TranslatePoint(default, TrackList) is { } top && y < top.Y + item.Bounds.Height)
            {
                return i;
            }
        }

        return count - 1;
    }
}
