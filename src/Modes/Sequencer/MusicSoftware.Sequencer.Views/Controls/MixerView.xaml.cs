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

    /// <summary>幅に入る帯の数を決める（横スクロールの代わりにページで切り替える）。</summary>
    private void OnStripsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ViewModel is { } vm)
        {
            vm.StripsPerPage = Math.Max(1, (int)(StripsHost.ActualWidth / StripOuterWidth));
        }
    }

    /// <summary>「＋エフェクト」：種類のメニューを出し、選んだものを追加する。</summary>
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

        if (menu.Items.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "（使えるエフェクトがありません）", IsEnabled = false });
        }

        menu.IsOpen = true;
    }
}
