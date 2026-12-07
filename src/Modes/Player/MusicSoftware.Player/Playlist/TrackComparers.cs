using MusicSoftware.Player.Models;

namespace MusicSoftware.Player.Playlist;

/// <summary>並べ替えの基準</summary>
public enum TrackSortKey
{
    /// <summary>タイトル</summary>
    Title,

    /// <summary>アーティスト</summary>
    Artist,

    /// <summary>長さ</summary>
    Duration,
}

/// <summary>並べ替えの比較方法を作る。</summary>
public static class TrackComparers
{
    /// <summary>基準に応じた比較方法を返す。</summary>
    public static IComparer<Track> For(TrackSortKey key) => key switch
    {
        TrackSortKey.Title => Comparer<Track>.Create((a, b) => string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase)),
        TrackSortKey.Artist => Comparer<Track>.Create((a, b) => string.Compare(a.Artist, b.Artist, StringComparison.CurrentCultureIgnoreCase)),
        TrackSortKey.Duration => Comparer<Track>.Create((a, b) => a.Info.Duration.CompareTo(b.Info.Duration)),
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };
}
