using Avalonia.Controls;
using MusicSoftware.Core.Help;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>使い方の手引き（「ヘルプ → 使い方」）。表示中のモードのページを最初に開く。WPF 版と同じ中身。</summary>
public partial class UserGuideWindow : DialogWindow
{
    /// <summary>デザイナー用（ページなし）。</summary>
    public UserGuideWindow()
        : this(Array.Empty<UserGuidePage>(), -1)
    {
    }

    /// <summary>作成する。</summary>
    /// <param name="pages">ページ（表示する順）</param>
    /// <param name="startIndex">最初に開くページ（範囲外なら選ばない）</param>
    public UserGuideWindow(IReadOnlyList<UserGuidePage> pages, int startIndex)
    {
        ArgumentNullException.ThrowIfNull(pages);
        InitializeComponent();
        PageList.ItemsSource = pages;
        EmptyText.IsVisible = pages.Count == 0;
        if (startIndex >= 0 && startIndex < pages.Count)
        {
            PageList.SelectedIndex = startIndex;
            ShowPage(pages[startIndex]);
        }
    }

    /// <summary>選んだページを右に出し、先頭から読めるようにする。</summary>
    private void OnPageChanged(object? sender, SelectionChangedEventArgs e) => ShowPage(PageList.SelectedItem as UserGuidePage);

    private void ShowPage(UserGuidePage? page)
    {
        PageTitle.Text = page?.Title ?? string.Empty;
        PageBody.Text = page?.Body ?? string.Empty;
        BodyScroll.Offset = default;
    }
}
