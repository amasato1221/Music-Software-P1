using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using MusicSoftware.Sequencer.ViewModels;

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
        ShowTrackSettings = dialog => TopLevel.GetTopLevel(this) is Window owner ? dialog.ShowDialog<bool>(owner) : Task.FromResult(false);

        // 再生位置の表示を 1秒に30回更新する
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => OnTick());
        _timer.Stop();
        AttachedToVisualTree += (_, _) => _timer.Start();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
        Roll.ViewChanged += (_, _) => UpdateScrollBars();
        HorizontalBar.ValueChanged += (_, e) => OnHorizontalScroll(e.NewValue);
        VerticalBar.ValueChanged += (_, e) => OnVerticalScroll(e.NewValue);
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
        };
        ApplyAudioLane(viewModel.IsAudioTrackSelected);
    }

    /// <summary>画面の状態</summary>
    public SequencerViewModel ViewModel { get; }

    /// <summary>トラック設定を出して OK かどうかを返す処理（テストでは画面を出さないものに替える）。</summary>
    internal Func<TrackSettingsWindow, Task<bool>> ShowTrackSettings { get; set; } = _ => Task.FromResult(false);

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
        ViewModel.UpdateMixerMeters();
        if (ViewModel.IsPlaying)
        {
            Roll.FollowPlayhead(ViewModel.PositionTick);
            Lanes.InvalidateVisual();
            AudioLane.InvalidateVisual();
        }
        else if (wasPlaying)
        {
            Roll.InvalidateVisual();
            Lanes.InvalidateVisual();
            AudioLane.InvalidateVisual();
        }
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
    /// 全画面表示のときは、上の操作の帯（1～5段目）とトラック一覧を隠し、打ち込み欄を広げる。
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
        MainToolbar.IsVisible = chrome;
        ViewBar.IsVisible = chrome;
        ChordBar.IsVisible = chrome;
        AccompanimentPanel.IsVisible = chrome;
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

    private void OnTrackDoubleTapped(object? sender, TappedEventArgs e) => _ = OpenTrackSettingsAsync(ViewModel.SelectedTrack);
}
