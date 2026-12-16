using MusicSoftware.Core.Help;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>ライセンス一覧（「ヘルプ → バージョン情報 → ライセンス一覧…」、Issue #177）。WPF 版と同じ中身。</summary>
public partial class LicenseWindow : DialogWindow
{
    /// <summary>デザイナー用（読めなかったときのページ）。</summary>
    public LicenseWindow()
        : this(ThirdPartyNotices.ToPage(null))
    {
    }

    /// <summary>作成する。</summary>
    /// <param name="page">表示する一覧（<see cref="ThirdPartyNotices.ToPage"/> で作ったもの）</param>
    public LicenseWindow(UserGuidePage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        InitializeComponent();
        PageTitle.Text = page.Title;
        PageBody.Text = page.Body;
    }
}
