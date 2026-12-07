using MusicSoftware.Player.Models;
using MusicSoftware.Player.Playlist;

namespace MusicSoftware.Player.Tests;

/// <summary>M3uPlaylist のテスト。</summary>
public class M3uPlaylistTests
{
    private static readonly string Dir = Path.Combine(Path.GetTempPath(), "m3u");

    [Fact]
    public void Parse_相対_絶対_fileURL_URL_コメント_空行()
    {
        string absolute = Path.Combine(Path.GetTempPath(), "other", "x.mp3");
        string fileUri = new Uri(Path.Combine(Path.GetTempPath(), "u", "y.flac")).AbsoluteUri;
        string text = "﻿#EXTM3U\r\n"
            + "#EXTINF:120,歌手 - 曲A\r\n"
            + "sub/a.mp3\r\n"
            + "\r\n"
            + "# コメント\n"
            + absolute + "\n"
            + "#EXTINF:-1\n"           // カンマなし → 題名なし
            + fileUri + "\n"
            + "#EXTINF:10,\n"          // 題名が空 → なし
            + "http://example.com/stream.mp3\n"
            + "bad scheme://x\n";          // URL として読めない → 読み飛ばす

        IReadOnlyList<M3uEntry> entries = M3uPlaylist.Parse(text, Dir);

        Assert.Equal(3, entries.Count);
        Assert.Equal(Path.GetFullPath(Path.Combine(Dir, "sub", "a.mp3")), entries[0].Path);
        Assert.Equal("歌手 - 曲A", entries[0].Title);
        Assert.Equal(absolute, entries[1].Path);
        Assert.Null(entries[1].Title);
        Assert.Equal(new Uri(fileUri).LocalPath, entries[2].Path);
        Assert.Null(entries[2].Title);
    }

    [Fact]
    public void Parse_題名は次の曲だけに付く()
    {
        IReadOnlyList<M3uEntry> entries = M3uPlaylist.Parse("#EXTINF:1,題名\na.mp3\nb.mp3", Dir);
        Assert.Equal("題名", entries[0].Title);
        Assert.Null(entries[1].Title);
    }

    [Fact]
    public void Parse_URLの後の題名は捨てる()
    {
        IReadOnlyList<M3uEntry> entries = M3uPlaylist.Parse("#EXTINF:1,配信\nhttps://a/b.mp3\nc.mp3", Dir);
        Assert.Single(entries);
        Assert.Null(entries[0].Title);
    }

    [Fact]
    public void Parse_引数null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => M3uPlaylist.Parse(null!, Dir));
        Assert.Throws<ArgumentNullException>(() => M3uPlaylist.Parse("", null!));
    }

    [Fact]
    public void Serialize_同じフォルダ以下は相対_外は絶対_長さと名前()
    {
        string playlist = Path.Combine(Dir, "list.m3u8");
        var inside = new Track(Path.Combine(Dir, "sub", "a.mp3")) { Info = new TrackInfo("曲A", "歌手", "", TimeSpan.FromSeconds(61.6)) };
        string outsidePath = Path.Combine(Path.GetTempPath(), "other", "b.mp3");
        var outside = new Track(outsidePath);

        string text = M3uPlaylist.Serialize([inside, outside], playlist);

        string expected = "#EXTM3U\r\n"
            + "#EXTINF:62,歌手 - 曲A\r\n"
            + Path.Combine("sub", "a.mp3") + "\r\n"
            + "#EXTINF:-1,b\r\n"
            + outsidePath + "\r\n";
        Assert.Equal(expected, text);

        // 読み直すと同じ曲になる
        IReadOnlyList<M3uEntry> back = M3uPlaylist.Parse(text, Dir);
        Assert.Equal([inside.Path, outside.Path], back.Select(e => e.Path));
    }

    [Fact]
    public void Serialize_別のドライブは絶対パス()
    {
        // ドライブが分かれるのは Windows だけ（Linux では相対パスにできるため、ここでは確認しない）
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var track = new Track(@"Z:\music\a.mp3");
        string text = M3uPlaylist.Serialize([track], @"C:\lists\l.m3u8");
        Assert.Contains(@"Z:\music\a.mp3", text);
    }

    [Fact]
    public void Serialize_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => M3uPlaylist.Serialize(null!, "a.m3u"));
        Assert.Throws<ArgumentException>(() => M3uPlaylist.Serialize([], " "));
    }
}
