using MusicSoftware.Browser.Search;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Tests;

/// <summary>絞り込み（AssetFilter）。複数条件網羅の表は テスト仕様書 3.2。</summary>
public class AssetFilterTests
{
    private static AssetFacts Facts(AssetKind kind = AssetKind.Loop, bool favorite = false, params string[] tags) =>
        new("Funky Beat", "録音", kind, tags, favorite);

    /// <summary>種類・お気に入り・タグ・検索語の4条件の組み合わせ（MC-01～16）。</summary>
    [Theory]
    [InlineData(true, true, true, true, true)]
    [InlineData(true, true, true, false, false)]
    [InlineData(true, true, false, true, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, false, false, true, false)]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, true, true, true, false)]
    [InlineData(false, true, true, false, false)]
    [InlineData(false, true, false, true, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(false, false, true, true, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, false, false, false, false)]
    public void Matches_AllConditionsCombined(bool kindOk, bool favoriteOk, bool tagsOk, bool textOk, bool expected)
    {
        AssetFacts facts = Facts(AssetKind.Loop, favorite: favoriteOk, "ドラム");
        var query = new AssetQuery(
            textOk ? "funky" : "jazz",
            kindOk ? AssetKind.Loop : AssetKind.OneShot,
            tagsOk ? new[] { "ドラム" } : new[] { "ピアノ" },
            FavoritesOnly: true);
        Assert.Equal(expected, AssetFilter.Matches(facts, query));
    }

    [Fact]
    public void Matches_NoConditions_MatchesEverything()
    {
        Assert.True(AssetFilter.Matches(Facts(), AssetQuery.All));
        Assert.True(AssetFilter.Matches(Facts(), new AssetQuery("  ", null, Array.Empty<string>(), false)));
    }

    [Fact]
    public void Matches_FavoritesOnlyOff_IgnoresFavorite() =>
        Assert.True(AssetFilter.Matches(Facts(favorite: false), new AssetQuery(null, null, Array.Empty<string>(), false)));

    [Theory]
    // 語が名前・場所・タグのどれかに入っていればよい（各語ごと、すべての語が必要）
    [InlineData("beat", true)]           // 名前
    [InlineData("録音", true)]            // 場所
    [InlineData("どらむ", true)]          // タグ（ひらがな・カタカナの違いを無視）
    [InlineData("ＦＵＮＫＹ", true)]      // 全角・大文字の違いを無視
    [InlineData("funky　ドラム", true)]   // 全角空白で区切った2語、どちらもある
    [InlineData("funky jazz", false)]    // 2語のうち1語がない
    [InlineData("jazz", false)]
    public void Matches_Text(string text, bool expected) =>
        Assert.Equal(expected, AssetFilter.Matches(Facts(AssetKind.Loop, false, "ドラム"), new AssetQuery(text, null, Array.Empty<string>(), false)));

    [Fact]
    public void Matches_RequiresEveryTag()
    {
        AssetFacts facts = Facts(AssetKind.Loop, false, "ドラム", "Rock");
        Assert.True(AssetFilter.Matches(facts, new AssetQuery(null, null, new[] { "rock", "ドラム" }, false)));
        Assert.False(AssetFilter.Matches(facts, new AssetQuery(null, null, new[] { "rock", "ピアノ" }, false)));
    }

    [Fact]
    public void Helpers()
    {
        Assert.Empty(AssetFilter.SplitWords(null));
        Assert.Equal(new[] { "a", "b", "c" }, AssetFilter.SplitWords(" a\tb　c "));
        Assert.True(AssetFilter.TagEquals("ロック", "ﾛｯｸ"));
        Assert.Throws<ArgumentNullException>(() => AssetFilter.ContainsLoose(null!, "a"));
        Assert.Throws<ArgumentNullException>(() => AssetFilter.ContainsLoose("a", null!));
        Assert.Throws<ArgumentNullException>(() => AssetFilter.Matches(null!, AssetQuery.All));
        Assert.Throws<ArgumentNullException>(() => AssetFilter.Matches(Facts(), null!));
    }
}
