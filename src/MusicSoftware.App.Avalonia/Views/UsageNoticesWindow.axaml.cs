using MusicSoftware.Core.Help;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>「ヘルプ → 利用上の注意」：初回の同意のあとは画面に出さない注意書きをまとめて見せる。</summary>
public partial class UsageNoticesWindow : DialogWindow
{
    /// <summary>デザイナー用。</summary>
    public UsageNoticesWindow()
        : this(Array.Empty<UsageNotice>())
    {
    }

    /// <summary>作成する。</summary>
    /// <param name="notices">表示する注意書き（表示する順）</param>
    public UsageNoticesWindow(IReadOnlyList<UsageNotice> notices)
    {
        ArgumentNullException.ThrowIfNull(notices);
        InitializeComponent();
        NoticeList.ItemsSource = notices;
    }
}
