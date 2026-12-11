using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Core.Help;

namespace MusicSoftware.App.Views;

/// <summary>使い方の手引き（「ヘルプ → 使い方」）。表示中のモードのページを最初に開く。</summary>
public partial class UserGuideWindow : Window
{
    /// <summary>作成する。</summary>
    /// <param name="pages">ページ（表示する順）</param>
    /// <param name="startIndex">最初に開くページ（範囲外なら選ばない）</param>
    public UserGuideWindow(IReadOnlyList<UserGuidePage> pages, int startIndex)
    {
        ArgumentNullException.ThrowIfNull(pages);
        InitializeComponent();
        PageList.ItemsSource = pages;
        EmptyText.Visibility = pages.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (startIndex >= 0 && startIndex < pages.Count)
        {
            PageList.SelectedIndex = startIndex;
        }
    }

    /// <summary>選んだページを右に出し、先頭から読めるようにする。</summary>
    private void OnPageChanged(object sender, SelectionChangedEventArgs e)
    {
        var page = PageList.SelectedItem as UserGuidePage;
        PageTitle.Text = page?.Title ?? string.Empty;
        PageBody.Text = page?.Body ?? string.Empty;
        BodyScroll.ScrollToTop();
    }
}
