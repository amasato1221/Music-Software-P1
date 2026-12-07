namespace MusicSoftware.Player.Models;

/// <summary>曲の情報（タグから読み取ったもの）。</summary>
/// <param name="Title">タイトル（タグがなければファイル名）</param>
/// <param name="Artist">アーティスト（不明なら空）</param>
/// <param name="Album">アルバム（不明なら空）</param>
/// <param name="Duration">長さ（不明なら 0）</param>
/// <param name="CoverImage">ジャケット画像のデータ（なければ null）</param>
public sealed record TrackInfo(string Title, string Artist, string Album, TimeSpan Duration, byte[]? CoverImage = null)
{
    /// <summary>ファイル名だけから作る（タグを読めないときの既定値）。</summary>
    public static TrackInfo FromPath(string path) =>
        new(System.IO.Path.GetFileNameWithoutExtension(path), string.Empty, string.Empty, TimeSpan.Zero);
}
