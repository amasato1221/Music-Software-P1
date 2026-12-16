using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>ミキサーの画面。DataContext は <see cref="MixerViewModel"/>。</summary>
public partial class MixerView : UserControl
{
    /// <summary>帯1本の幅</summary>
    public const double StripWidth = 118;

    /// <summary>帯1本の余白込みの幅</summary>
    private const double StripOuterWidth = StripWidth + 4;

    /// <summary>作成する。</summary>
    public MixerView()
    {
        InitializeComponent();
    }

    private MixerViewModel? ViewModel => DataContext as MixerViewModel;

    /// <summary>名前の帯の右クリック：トラックの帯ならトラック一覧と同じメニューを出す（Issue #168）。</summary>
    private void OnStripNameRightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MixerStripViewModel strip } element && strip.IsTrack)
        {
            e.Handled = true;
            TrackContextMenu.Open(element, strip.BuildTrackMenu());
        }
    }

    /// <summary>音量の入力欄が出たら、文字を全部選んでキーを受けられるようにする。</summary>
    private void OnVolumeInputVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox box && box.IsVisible)
        {
            box.Dispatcher.BeginInvoke(() =>
            {
                box.Focus();
                box.SelectAll();
            });
        }
    }

    /// <summary>音量の入力欄から出たら、入力した数値で決める（読めない数値なら取り消す）。</summary>
    private void OnVolumeInputLostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: MixerStripViewModel strip } && !strip.CommitVolumeInput())
        {
            strip.IsEditingVolume = false;
        }
    }

    /// <summary>幅に入る帯の数を決める（横スクロールの代わりにページで切り替える）。</summary>
    private void OnStripsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ViewModel is { } vm)
        {
            vm.StripsPerPage = Math.Max(1, (int)(StripsHost.ActualWidth / StripOuterWidth));
        }
    }

    /// <summary>「＋エフェクト」：種類のメニューを出し、選んだものを追加する。VST3 が使えれば、探したプラグインを下の「VST3」にまとめて出す。</summary>
    private void OnAddInsertClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: MixerStripViewModel strip } button || ViewModel is not { } vm)
        {
            return;
        }

        var menu = new ContextMenu { PlacementTarget = button };
        foreach (var type in vm.EffectTypes)
        {
            var item = new MenuItem { Header = type.Name };
            string id = type.TypeId;
            item.Click += (_, _) => strip.AddInsertCommand.Execute(id);
            menu.Items.Add(item);
        }

        if (vm.IsVst3Available)
        {
            var vst3 = new MenuItem { Header = "VST3" };
            foreach (var plugin in vm.ScanVst3Effects())
            {
                var item = new MenuItem { Header = plugin.Name, ToolTip = plugin.Path };
                var info = plugin;
                item.Click += (_, _) => strip.AddPluginInsertCommand.Execute(info);
                vst3.Items.Add(item);
            }

            if (vst3.Items.Count == 0)
            {
                vst3.Items.Add(new MenuItem { Header = "（VST3 プラグインが見つかりません）", IsEnabled = false });
            }

            menu.Items.Add(new Separator());
            menu.Items.Add(vst3);
        }

        if (menu.Items.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "（使えるエフェクトがありません）", IsEnabled = false });
        }

        menu.IsOpen = true;
    }
}
