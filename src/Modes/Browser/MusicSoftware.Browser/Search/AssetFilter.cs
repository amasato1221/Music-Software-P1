using System.Globalization;

namespace MusicSoftware.Browser.Search;

/// <summary>
/// 絞り込みの判定。文字の比べ方は、大文字・小文字、全角・半角、ひらがな・カタカナの違いを無視する。
/// </summary>
public static class AssetFilter
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;
    private static readonly CompareInfo Compare = CultureInfo.GetCultureInfo("ja-JP").CompareInfo;

    /// <summary>条件に合うか。</summary>
    public static bool Matches(AssetFacts facts, AssetQuery query)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(query);
        bool kindOk = query.Kind is null || facts.Kind == query.Kind;
        bool favoriteOk = !query.FavoritesOnly || facts.IsFavorite;
        return kindOk && favoriteOk && HasAllTags(facts, query.RequiredTags) && MatchesText(facts, query.Text);
    }

    /// <summary>検索語を語ごとに分ける（半角・全角の空白で区切る）。</summary>
    public static IReadOnlyList<string> SplitWords(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? Array.Empty<string>()
            : text.Split(new[] { ' ', '　', '\t' }, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>文字列に語が含まれるか（違いを無視して比べる）。</summary>
    public static bool ContainsLoose(string text, string word)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(word);
        return Compare.IndexOf(text, word, Loose) >= 0;
    }

    /// <summary>タグが同じか（違いを無視して比べる）。</summary>
    public static bool TagEquals(string a, string b) => Compare.Compare(a, b, Loose) == 0;

    private static bool HasAllTags(AssetFacts facts, IReadOnlyCollection<string> required)
    {
        foreach (string tag in required)
        {
            if (!facts.Tags.Any(t => TagEquals(t, tag)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchesText(AssetFacts facts, string? text)
    {
        // 語ごとに、名前・場所・タグのどれかに含まれていればよい
        foreach (string word in SplitWords(text))
        {
            bool found = ContainsLoose(facts.Name, word)
                || ContainsLoose(facts.SourceName, word)
                || facts.Tags.Any(t => ContainsLoose(t, word));
            if (!found)
            {
                return false;
            }
        }

        return true;
    }
}
