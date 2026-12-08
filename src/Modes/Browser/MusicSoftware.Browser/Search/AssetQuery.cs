using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Search;

/// <summary>
/// 絞り込みの条件。すべての条件を満たす素材だけを出す（AND）。
/// </summary>
/// <param name="Text">検索語（空白で区切ると、すべての語を含むものだけ）。空なら条件なし</param>
/// <param name="Kind">種類（null ならすべて）</param>
/// <param name="RequiredTags">すべて付いている必要があるタグ</param>
/// <param name="FavoritesOnly">お気に入りだけ</param>
public sealed record AssetQuery(string? Text, AssetKind? Kind, IReadOnlyCollection<string> RequiredTags, bool FavoritesOnly)
{
    /// <summary>条件なし</summary>
    public static AssetQuery All { get; } = new(null, null, Array.Empty<string>(), false);
}

/// <summary>絞り込みに使う素材の情報。</summary>
/// <param name="Name">名前</param>
/// <param name="SourceName">場所の名前</param>
/// <param name="Kind">種類（手直し後）</param>
/// <param name="Tags">タグ（自動のタグも含む）</param>
/// <param name="IsFavorite">お気に入り</param>
public sealed record AssetFacts(string Name, string SourceName, AssetKind Kind, IReadOnlyList<string> Tags, bool IsFavorite);
