using System.Windows;
using MusicSoftware.Core.Help;

namespace MusicSoftware.App.Views;

/// <summary>利用上の注意（「ヘルプ → 利用上の注意」）。</summary>
public partial class UsageNoticesWindow : Window
{
    /// <summary>作成する。</summary>
    /// <param name="notices">表示する注意書き（表示する順）</param>
    public UsageNoticesWindow(IReadOnlyList<UsageNotice> notices)
    {
        ArgumentNullException.ThrowIfNull(notices);
        InitializeComponent();
        NoticeList.ItemsSource = notices;
    }
}
