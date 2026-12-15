using System.Windows;
using MusicSoftware.Core.Help;

namespace MusicSoftware.App.Views;

/// <summary>ライセンス一覧（「ヘルプ → バージョン情報 → ライセンス一覧…」、Issue #177）。</summary>
public partial class LicenseWindow : Window
{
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
