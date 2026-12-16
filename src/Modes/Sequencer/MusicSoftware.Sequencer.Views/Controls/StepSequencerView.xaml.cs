using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>チャンネルラック（ステップ入力）の画面。DataContext は <see cref="SequencerViewModel"/>。</summary>
public partial class StepSequencerView : UserControl
{
    /// <summary>行の頭（選択の印・ミュート・音量・行き先・名前）の幅</summary>
    public const double HeaderWidth = 334;

    /// <summary>ホイール1目盛りで変える強さ</summary>
    public const int WheelVelocityStep = 8;

    /// <summary>作成する。</summary>
    public StepSequencerView()
    {
        InitializeComponent();
    }

    /// <summary>行の頭の幅（XAML の列幅用）</summary>
    public static GridLength HeaderWidthLength { get; } = new(HeaderWidth);

    private SequencerViewModel? ViewModel => DataContext as SequencerViewModel;

    /// <summary>再生位置の線を動かす（シーケンサー画面のタイマーから呼ぶ）。</summary>
    public void UpdatePlayhead()
    {
        if (ViewModel is not { } vm || !vm.IsPlaying || !IsVisible)
        {
            Playhead.Visibility = Visibility.Collapsed;
            return;
        }

        StepSequencerViewModel steps = vm.Steps;
        long start = steps.RangeStartTick;
        long end = steps.RangeEndTick;
        long tick = vm.PositionTick;
        double stepsWidth = RowScroller.ViewportWidth - HeaderWidth;
        if (tick < start || tick >= end || stepsWidth <= 0)
        {
            Playhead.Visibility = Visibility.Collapsed;
            return;
        }

        Canvas.SetLeft(Playhead, HeaderWidth + ((tick - start) / (double)(end - start) * stepsWidth));
        Playhead.Height = Math.Max(0, RowScroller.ActualHeight);
        Playhead.Visibility = Visibility.Visible;
    }

    private void OnAddRowClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        var menu = new ContextMenu { PlacementTarget = AddRowButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (DrumKitInfo kit in DrumLibrary.Kits)
        {
            string preset = DrumLibrary.KitPrefix + kit.Name;
            var kitItem = new MenuItem { Header = $"内蔵ドラム（{kit.Name}）" };
            foreach (DrumSoundInfo sound in DrumMap.Sounds)
            {
                var item = new MenuItem { Header = sound.Name };
                item.Click += (_, _) => vm.AddDrumRow(preset, sound);
                kitItem.Items.Add(item);
            }

            menu.Items.Add(kitItem);
        }

        menu.Items.Add(new Separator());
        var fileItem = new MenuItem { Header = "WAV ファイルから…" };
        fileItem.Click += (_, _) => vm.AddSoundFileRows();
        menu.Items.Add(fileItem);

        var importedItem = new MenuItem { Header = "取り込んだ音から" };
        foreach (string file in vm.Drums.ListUserSounds())
        {
            var item = new MenuItem { Header = file };
            item.Click += (_, _) => vm.AddImportedSoundRow(file);
            importedItem.Items.Add(item);
        }

        importedItem.IsEnabled = importedItem.Items.Count > 0;
        menu.Items.Add(importedItem);

        var samplerItem = new MenuItem { Header = "サンプラーのキットから" };
        foreach (string preset in vm.GetSamplerPadPresets())
        {
            var kitItem = new MenuItem { Header = preset };
            for (int pad = 0; pad < 16; pad++)
            {
                int index = pad;
                var item = new MenuItem { Header = $"パッド {pad + 1}" };
                item.Click += (_, _) => vm.AddSamplerPadRow(preset, index);
                kitItem.Items.Add(item);
            }

            samplerItem.Items.Add(kitItem);
        }

        samplerItem.IsEnabled = samplerItem.Items.Count > 0;
        menu.Items.Add(samplerItem);
        menu.IsOpen = true;
    }

    private void OnRowNameClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm && RowOf(sender) is { } row)
        {
            vm.OpenInPianoRoll(row.Track);
        }
    }

    private void OnMiniNotesClick(object sender, MouseButtonEventArgs e) => OnRowNameClick(sender, e);

    /// <summary>行の名前の右クリック：トラック一覧と同じメニュー（先頭に「ピアノロールで開く」）を出す（Issue #168）。</summary>
    private void OnRowNameRightClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel is { } vm && RowOf(sender) is { } row && sender is FrameworkElement element)
        {
            e.Handled = true;
            TrackContextMenu.Open(element, TrackMenu.Build(vm, row.Track, openInPianoRoll: true));
        }
    }

    /// <summary>マス目の上のホイールで強さを変える（オフのマス目では何もしない）。</summary>
    private void OnStepWheel(object sender, MouseWheelEventArgs e)
    {
        // オンのマス目ではラックをスクロールさせない（強さが上限・下限でも）
        if ((sender as FrameworkElement)?.DataContext is StepCellViewModel { IsOn: true } cell)
        {
            cell.ChangeVelocity(Math.Sign(e.Delta) * WheelVelocityStep);
            e.Handled = true;
        }
    }

    private static StepRowViewModel? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as StepRowViewModel;
}
