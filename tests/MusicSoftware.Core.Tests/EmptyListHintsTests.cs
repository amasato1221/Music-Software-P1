using System.Collections;
using MusicSoftware.Core.Help;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// 一覧が空のときの案内（Issue #190）の判定のテスト。docs/tests/共通基盤_テスト仕様書.md 3.37。
/// 判定ごとに命令・判定条件・条件・複数条件網羅になるよう組み合わせを選んでいる（表は仕様書）。
/// </summary>
public class EmptyListHintsTests
{
    // ───── ShouldShow：count == 0 && !IsNullOrEmpty(message) ─────

    /// <summary>複数条件網羅：件数 0／1 × 文 なし（null）・空・あり</summary>
    [Theory]
    [InlineData(0, "案内", true)]
    [InlineData(0, null, false)]
    [InlineData(0, "", false)]
    [InlineData(1, "案内", false)]
    [InlineData(1, null, false)]
    [InlineData(3, "", false)]
    public void 件数が0で文があるときだけ出す(int count, string? message, bool expected)
        => Assert.Equal(expected, EmptyListHints.ShouldShow(count, message));

    // ───── CountOf ─────

    [Fact]
    public void 一覧がなければ0件() => Assert.Equal(0, EmptyListHints.CountOf(null));

    [Fact]
    public void ICollectionはその件数() => Assert.Equal(2, EmptyListHints.CountOf(new List<int> { 1, 2 }));

    /// <summary>ICollection でない一覧は数える（0 件・複数件の両方でくり返しの中を通る／通らない）</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void ICollectionでない一覧は数える(int count)
        => Assert.Equal(count, EmptyListHints.CountOf(new PlainEnumerable(count)));

    // ───── ForAssets ─────

    /// <summary>
    /// 判定の順：表示中が 1 件以上 → null、探している最中 → 探している、全体 0 件 → フォルダの追加、絞り込み中 → 絞り込みを外す、それ以外 → null。
    /// </summary>
    [Theory]
    [InlineData(5, 2, true, true, null)]           // 表示中があれば、ほかの条件に関係なく出さない
    [InlineData(0, 0, false, true, "scanning")]     // 探している最中
    [InlineData(5, 0, true, true, "scanning")]      // 探している最中は絞り込みより先
    [InlineData(0, 0, false, false, "none")]        // 素材が 1 つもない
    [InlineData(0, 0, true, false, "none")]         // 素材がないときは絞り込み中でもフォルダの追加
    [InlineData(5, 0, true, false, "filtered")]     // 絞り込みで 0 件
    [InlineData(5, 0, false, false, null)]          // 素材はあるのに絞り込みもなく 0 件（ふつうは起きない）
    public void 素材ブラウザの案内を決める(int total, int shown, bool isFiltered, bool isScanning, string? expected)
    {
        EmptyListHint? hint = EmptyListHints.ForAssets(total, shown, isFiltered, isScanning);
        EmptyListHint? want = expected switch
        {
            "scanning" => EmptyListHints.AssetsScanning,
            "none" => EmptyListHints.AssetsNone,
            "filtered" => EmptyListHints.AssetsFilteredOut,
            _ => null,
        };
        Assert.Same(want, hint);
    }

    [Fact]
    public void 素材の案内のボタンの名前()
    {
        Assert.Null(EmptyListHints.AssetsScanning.ActionLabel);
        Assert.Equal("フォルダを追加…", EmptyListHints.AssetsNone.ActionLabel);
        Assert.Equal("絞り込みを外す", EmptyListHints.AssetsFilteredOut.ActionLabel);
    }

    // ───── IsAssetFilterActive：検索語 || 種類 || タグ || お気に入り ─────

    /// <summary>
    /// 条件網羅・複数条件網羅（OR は「どれか1つだけ真」の4通りと「すべて偽」で各条件が結果を決めることを確かめる）。
    /// 検索語は null・空・空白だけ（条件なし）と文字あり（条件あり）。
    /// </summary>
    [Theory]
    [InlineData(null, false, 0, false, false)]
    [InlineData("", false, 0, false, false)]
    [InlineData("  ", false, 0, false, false)]
    [InlineData("kick", false, 0, false, true)]
    [InlineData(null, true, 0, false, true)]
    [InlineData(null, false, 2, false, true)]
    [InlineData(null, false, 0, true, true)]
    [InlineData("kick", true, 1, true, true)]
    public void 絞り込みの条件があるか(string? search, bool hasKind, int tags, bool favorites, bool expected)
        => Assert.Equal(expected, EmptyListHints.IsAssetFilterActive(search, hasKind, tags, favorites));

    // ───── ShouldShowPianoRollHint：MIDI トラック選択 && !ノート && !クリップ ─────

    /// <summary>複数条件網羅（3 条件の 8 通りすべて）</summary>
    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, true, true, false)]
    public void ピアノロールの案内は空の曲でMIDIトラックを選んでいるときだけ(bool noteTrack, bool hasNotes, bool hasClips, bool expected)
        => Assert.Equal(expected, EmptyListHints.ShouldShowPianoRollHint(noteTrack, hasNotes, hasClips));

    // ───── 文の中身 ─────

    [Fact]
    public void 各案内に文がありボタンは決まった所だけ()
    {
        EmptyListHint[] all =
        {
            EmptyListHints.Recordings, EmptyListHints.AssetsScanning, EmptyListHints.AssetsNone, EmptyListHints.AssetsFilteredOut,
            EmptyListHints.Kits, EmptyListHints.Inserts, EmptyListHints.PianoRoll,
        };
        Assert.All(all, h => Assert.False(string.IsNullOrWhiteSpace(h.Message)));
        Assert.Null(EmptyListHints.Recordings.ActionLabel);
        Assert.Null(EmptyListHints.Kits.ActionLabel);
        Assert.Null(EmptyListHints.Inserts.ActionLabel);
        Assert.Equal("サンプル曲を開く", EmptyListHints.PianoRoll.ActionLabel);
        Assert.Contains("録音", EmptyListHints.Recordings.Message);
        Assert.Contains("保存", EmptyListHints.KitsDetail);
    }

    /// <summary>ICollection でない一覧（yield で返す）</summary>
    private sealed class PlainEnumerable(int count) : IEnumerable
    {
        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < count; i++)
            {
                yield return i;
            }
        }
    }
}
