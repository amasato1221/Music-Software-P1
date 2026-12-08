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

    /// <summary>作成する。</summary>
    public SequencerView(SequencerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        ViewModel = viewModel;
        viewModel.ExportDialogHandler = dialog => new ExportWindow(dialog) { Owner = Window.GetWindow(this) }.ShowDialog() == true;

        // 再生位置の表示を 1秒に30回更新する
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => OnTick();
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
        Roll.ViewChanged += (_, _) => UpdateScrollBars();
        Roll.SizeChanged += (_, _) => UpdateScrollBars();
    }

    /// <summary>画面の状態</summary>
    public SequencerViewModel ViewModel { get; }

    private void OnTick()
    {
        bool wasPlaying = ViewModel.IsPlaying;
        ViewModel.RefreshPosition();
        StepsView.UpdatePlayhead();
        ViewModel.UpdateMixerMeters();
        if (ViewModel.IsPlaying)
        {
            Roll.FollowPlayhead(ViewModel.PositionTick);
            FollowScore(ViewModel.PositionTick);
            Lanes.InvalidateVisual();
        }
        else if (wasPlaying)
        {
            Roll.InvalidateVisual();
            ScoreCanvas.Playhead = null;
            Lanes.InvalidateVisual();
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
        if (ScoreCanvas.SystemBoundsAt(tick) is (double top, double height)
            && (top < ScoreScroll.VerticalOffset || top + height > ScoreScroll.VerticalOffset + ScoreScroll.ViewportHeight))
        {
            ScoreScroll.ScrollToVerticalOffset(top);
        }
    }

    private void OnPrintScore(object sender, RoutedEventArgs e) => ScorePrinter.Print(ViewModel);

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

    private void OnHorizontalScroll(object sender, ScrollEventArgs e) => ViewModel.PianoRoll.ScrollTick = e.NewValue;

    private void OnVerticalScroll(object sender, ScrollEventArgs e) => ViewModel.PianoRoll.TopNote = 127 - (int)Math.Round(e.NewValue);

    private void OnTrackDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel.SelectedTrack is not { } track)
        {
            return;
        }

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
}
