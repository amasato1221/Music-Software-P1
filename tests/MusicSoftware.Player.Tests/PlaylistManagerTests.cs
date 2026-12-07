using MusicSoftware.Player.Models;
using MusicSoftware.Player.Playlist;

namespace MusicSoftware.Player.Tests;

/// <summary>PlaylistManager のテスト（詳細設計書 4.3 の決まり）。</summary>
public class PlaylistManagerTests
{
    private static PlaylistManager Create(int count, int seed = 1)
    {
        var manager = new PlaylistManager(new Random(seed));
        manager.Add(Enumerable.Range(0, count).Select(i => new Track($"/m/{i}.mp3")));
        return manager;
    }

    private static string Name(Track? t) => t is null ? "なし" : Path.GetFileNameWithoutExtension(t.Path);

    [Fact]
    public void 作成_乱数がnull_例外() => Assert.Throws<ArgumentNullException>(() => new PlaylistManager(null!));

    [Fact]
    public void 追加_null_例外() => Assert.Throws<ArgumentNullException>(() => Create(0).Add(null!));

    [Fact]
    public void 追加_最初の位置を返す_空なら負()
    {
        PlaylistManager m = Create(2);
        Assert.Equal(2, m.Add([new Track("/m/x.mp3"), new Track("/m/y.mp3")]));
        Assert.Equal(-1, m.Add([]));
        Assert.Equal(4, m.Tracks.Count);
    }

    // ── MoveNext：条件 A=!userRequested, B=Repeat==One, C=現在の曲あり（MCC 表 No.1～8）──

    [Theory]
    [InlineData(false, RepeatMode.One, true, "1")]    // No.1 自動・1曲・現在あり → 同じ曲
    [InlineData(false, RepeatMode.One, false, "0")]   // No.2 自動・1曲・現在なし → 先頭
    [InlineData(false, RepeatMode.None, true, "2")]   // No.3 自動・なし・現在あり → 次
    [InlineData(false, RepeatMode.None, false, "0")]  // No.4 自動・なし・現在なし → 先頭
    [InlineData(true, RepeatMode.One, true, "2")]     // No.5 手動・1曲・現在あり → 次
    [InlineData(true, RepeatMode.One, false, "0")]    // No.6 手動・1曲・現在なし → 先頭
    [InlineData(true, RepeatMode.None, true, "2")]    // No.7 手動・なし・現在あり → 次
    [InlineData(true, RepeatMode.None, false, "0")]   // No.8 手動・なし・現在なし → 先頭
    public void MoveNext_複数条件網羅(bool userRequested, RepeatMode repeat, bool hasCurrent, string expected)
    {
        PlaylistManager m = Create(3);
        m.Repeat = repeat;
        if (hasCurrent)
        {
            m.Select(1);
        }

        Assert.True(m.MoveNext(userRequested));
        Assert.Equal(expected, Name(m.Current));
    }

    [Fact]
    public void MoveNext_曲なし_false()
    {
        PlaylistManager m = Create(0);
        Assert.False(m.MoveNext(true));
        Assert.Null(m.Current);
    }

    [Fact]
    public void MoveNext_最後でリピートなし_false()
    {
        PlaylistManager m = Create(2);
        m.Select(1);
        Assert.False(m.MoveNext(false));
        Assert.Equal("1", Name(m.Current));
    }

    [Theory]
    [InlineData(RepeatMode.All, false)]
    [InlineData(RepeatMode.One, true)]   // 1曲リピートでもボタンなら先頭へ
    public void MoveNext_最後でリピートあり_先頭へ(RepeatMode repeat, bool user)
    {
        PlaylistManager m = Create(3);
        m.Repeat = repeat;
        m.Select(2);
        Assert.True(m.MoveNext(user));
        Assert.Equal("0", Name(m.Current));
    }

    [Fact]
    public void MoveNext_同じ曲でも通知する()
    {
        PlaylistManager m = Create(2);
        m.Repeat = RepeatMode.One;
        m.Select(0);
        int count = 0;
        m.CurrentChanged += (_, _) => count++;
        m.MoveNext(false);
        Assert.Equal(1, count);
        Assert.True(m.Current!.IsCurrent);
    }

    [Fact]
    public void MoveNext_シャッフル全曲_一周後は並びを作り直し直前の曲を避ける()
    {
        for (int seed = 0; seed < 30; seed++)
        {
            PlaylistManager m = Create(4, seed);
            m.Repeat = RepeatMode.All;
            m.Shuffle = true;
            var played = new List<Track>();
            Assert.True(m.MoveNext(true));
            for (int i = 0; i < 4; i++)
            {
                played.Add(m.Current!);
                Assert.True(m.MoveNext(false));
            }

            // 一周で全曲を1回ずつ再生する
            Assert.Equal(4, played.Distinct().Count());

            // 次の周の最初は、直前（前の周の最後）の曲ではない
            Assert.NotSame(played[^1], m.Current);
            Assert.Same(m.Current, m.PlayOrder[0]);
        }
    }

    [Fact]
    public void MoveNext_シャッフル1曲だけ_同じ曲で続ける()
    {
        PlaylistManager m = Create(1);
        m.Repeat = RepeatMode.All;
        m.Shuffle = true;
        m.Select(0);
        Assert.True(m.MoveNext(true));
        Assert.Equal("0", Name(m.Current));
    }

    // ── MovePrevious ──

    [Fact]
    public void MovePrevious_現在なし_false()
    {
        Assert.False(Create(3).MovePrevious());
    }

    [Fact]
    public void MovePrevious_前がある_前へ()
    {
        PlaylistManager m = Create(3);
        m.Select(2);
        Assert.True(m.MovePrevious());
        Assert.Equal("1", Name(m.Current));
    }

    [Theory]
    [InlineData(RepeatMode.All, true, "2")]
    [InlineData(RepeatMode.None, false, "0")]
    [InlineData(RepeatMode.One, false, "0")]
    public void MovePrevious_先頭(RepeatMode repeat, bool expected, string current)
    {
        PlaylistManager m = Create(3);
        m.Repeat = repeat;
        m.Select(0);
        Assert.Equal(expected, m.MovePrevious());
        Assert.Equal(current, Name(m.Current));
    }

    [Fact]
    public void MovePrevious_シャッフル中は並びの前へ()
    {
        PlaylistManager m = Create(5, 7);
        m.Select(3);
        m.Shuffle = true;
        m.MoveNext(true);
        Track second = m.Current!;
        Assert.True(m.MovePrevious());
        Assert.Equal("3", Name(m.Current));
        Assert.Same(second, m.PlayOrder[1]);
    }

    // ── 選択・削除・移動・並べ替え ──

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void Select_範囲外_false(int index) => Assert.False(Create(3).Select(index));

    [Fact]
    public void Select_印が付け替わる()
    {
        PlaylistManager m = Create(3);
        m.Select(0);
        m.Select(2);
        Assert.False(m.Tracks[0].IsCurrent);
        Assert.True(m.Tracks[2].IsCurrent);
        Assert.Equal(2, m.CurrentIndex);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void RemoveAt_範囲外_false(int index) => Assert.False(Create(3).RemoveAt(index));

    [Fact]
    public void RemoveAt_現在の曲_曲なしになる()
    {
        PlaylistManager m = Create(3);
        m.Select(1);
        Track removed = m.Current!;
        Assert.True(m.RemoveAt(1));
        Assert.Null(m.Current);
        Assert.Equal(-1, m.CurrentIndex);
        Assert.False(removed.IsCurrent);
    }

    [Fact]
    public void RemoveAt_前の曲_現在の位置がずれる()
    {
        PlaylistManager m = Create(3);
        m.Select(2);
        Assert.True(m.RemoveAt(0));
        Assert.Equal(1, m.CurrentIndex);
        Assert.Equal("2", Name(m.Current));
    }

    [Fact]
    public void RemoveAt_シャッフル中_並びからも消える()
    {
        PlaylistManager m = Create(3);
        m.Shuffle = true;
        Track removed = m.Tracks[1];
        m.RemoveAt(1);
        Assert.DoesNotContain(removed, m.PlayOrder);
        Assert.Equal(2, m.PlayOrder.Count);
    }

    [Fact]
    public void Clear_全部消えて曲なし()
    {
        PlaylistManager m = Create(3);
        m.Shuffle = true;
        m.Select(0);
        m.Clear();
        Assert.Empty(m.Tracks);
        Assert.Empty(m.PlayOrder);
        Assert.Null(m.Current);
        Assert.Equal(-1, m.FirstIndex());
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(3, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 3)]
    public void Move_範囲外_false(int from, int to) => Assert.False(Create(3).Move(from, to));

    [Fact]
    public void Move_移動しても現在の曲は同じ()
    {
        PlaylistManager m = Create(3);
        m.Select(0);
        Assert.True(m.Move(0, 2));
        Assert.Equal(["1", "2", "0"], m.Tracks.Select(Name));
        Assert.Equal(2, m.CurrentIndex);
        Assert.True(m.Move(1, 1));
        Assert.Equal(["1", "2", "0"], m.Tracks.Select(Name));
    }

    [Fact]
    public void Sort_昇順と降順_同じ値は元の順()
    {
        var m = new PlaylistManager(new Random(1));
        Track a = new("/m/a.mp3") { Info = new TrackInfo("B", "x", "", TimeSpan.FromSeconds(3)) };
        Track b = new("/m/b.mp3") { Info = new TrackInfo("A", "y", "", TimeSpan.FromSeconds(1)) };
        Track c = new("/m/c.mp3") { Info = new TrackInfo("A", "z", "", TimeSpan.FromSeconds(2)) };
        m.Add([a, b, c]);
        m.Select(0);

        m.Sort(TrackComparers.For(TrackSortKey.Title), descending: false);
        Assert.Equal([b, c, a], m.Tracks);
        Assert.Same(a, m.Current);

        m.Sort(TrackComparers.For(TrackSortKey.Duration), descending: true);
        Assert.Equal([a, c, b], m.Tracks);

        m.Sort(TrackComparers.For(TrackSortKey.Artist), descending: false);
        Assert.Equal([a, b, c], m.Tracks);
    }

    [Fact]
    public void Sort_null_例外() => Assert.Throws<ArgumentNullException>(() => Create(1).Sort(null!, false));

    [Fact]
    public void TrackComparers_不明な基準_例外() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TrackComparers.For((TrackSortKey)99));

    // ── シャッフル ──

    [Fact]
    public void Shuffle_オンで現在の曲が先頭_全曲を含む_オフで元の並び()
    {
        PlaylistManager m = Create(6, 3);
        m.Select(4);
        m.Shuffle = true;
        m.Shuffle = true;   // 同じ値は何もしない
        Assert.Same(m.Tracks[4], m.PlayOrder[0]);
        Assert.Equal(6, m.PlayOrder.Distinct().Count());
        m.Shuffle = false;
        Assert.Same(m.Tracks, m.PlayOrder);
    }

    [Fact]
    public void Shuffle_現在なしでオン_FirstIndexは並びの先頭()
    {
        PlaylistManager m = Create(6, 3);
        m.Shuffle = true;
        Assert.Equal(m.Tracks.IndexOf(m.PlayOrder[0]), m.FirstIndex());
    }

    [Fact]
    public void 追加_シャッフル中は現在の曲より後ろに入る()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            PlaylistManager m = Create(3, seed);
            m.Shuffle = true;
            m.MoveNext(true);
            m.MoveNext(true);   // 2曲目を再生中
            var added = new Track("/m/new.mp3");
            m.Add([added]);
            Assert.True(m.PlayOrder.ToList().IndexOf(added) > m.PlayOrder.ToList().IndexOf(m.Current!));
        }
    }

    [Fact]
    public void 追加_シャッフル中で現在なし_どこかに入る()
    {
        PlaylistManager m = Create(3);
        m.Shuffle = true;
        var added = new Track("/m/new.mp3");
        m.Add([added]);
        Assert.Contains(added, m.PlayOrder);
        Assert.Equal(4, m.PlayOrder.Count);
    }
}
