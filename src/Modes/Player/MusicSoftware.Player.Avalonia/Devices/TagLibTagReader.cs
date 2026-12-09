using System.IO;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Services;

namespace MusicSoftware.Player.Avalonia.Devices;

/// <summary>TagLib# でタグ（ID3・Vorbis コメント・MP4 など）を読む。
/// WPF 版（MusicSoftware.Player.Views）と同じ内容の写し。段階5で WPF 版を消すときに1つにまとめる。</summary>
public sealed class TagLibTagReader : ITagReader
{
    /// <inheritdoc />
    public TrackInfo Read(string path)
    {
        using TagLib.File file = TagLib.File.Create(path);
        TagLib.Tag tag = file.Tag;
        string title = string.IsNullOrWhiteSpace(tag.Title) ? Path.GetFileNameWithoutExtension(path) : tag.Title.Trim();
        string artist = tag.FirstPerformer ?? tag.FirstAlbumArtist ?? string.Empty;
        byte[]? cover = tag.Pictures is { Length: > 0 } pictures ? pictures[0].Data.Data : null;
        return new TrackInfo(title, artist.Trim(), tag.Album?.Trim() ?? string.Empty, file.Properties?.Duration ?? TimeSpan.Zero, cover);
    }
}
