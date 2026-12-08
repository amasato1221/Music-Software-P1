namespace MusicSoftware.Browser.ViewModels;

/// <summary>素材ブラウザの設定（settings.json の "browser" 区画）。</summary>
public sealed class BrowserSettings
{
    /// <summary>検索語</summary>
    public string? SearchText { get; set; }

    /// <summary>種類の絞り込み（AssetKind の名前。null ならすべて）</summary>
    public string? KindFilter { get; set; }

    /// <summary>お気に入りだけ表示</summary>
    public bool FavoritesOnly { get; set; }
}
