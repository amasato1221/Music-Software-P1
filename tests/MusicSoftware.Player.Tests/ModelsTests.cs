using System.ComponentModel;
using MusicSoftware.Player.Models;

namespace MusicSoftware.Player.Tests;

/// <summary>Track・TrackInfo・TimeFormat・SupportedFormats のテスト。</summary>
public class ModelsTests
{
    [Theory]
    [InlineData(-5, "0:00")]
    [InlineData(0, "0:00")]
    [InlineData(65, "1:05")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3725, "1:02:05")]
    public void TimeFormat_境界値(int seconds, string expected) =>
        Assert.Equal(expected, TimeFormat.Format(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Track_作成_ファイル名が題名()
    {
        var track = new Track(Path.Combine("x", "曲名.flac"));
        Assert.Equal("曲名", track.Title);
        Assert.Equal(string.Empty, track.Artist);
        Assert.Equal(string.Empty, track.DurationText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Track_パスが空_例外(string? path) =>
        Assert.ThrowsAny<ArgumentException>(() => new Track(path!));

    [Fact]
    public void Track_情報の変更を通知_同じ値なら通知しない()
    {
        var track = new Track("a.mp3");
        var names = new List<string?>();
        track.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        var info = new TrackInfo("T", "A", "AL", TimeSpan.FromSeconds(90));
        track.Info = info;
        track.Info = info;
        Assert.Equal(["Info", "Title", "Artist", "DurationText"], names);
        Assert.Equal("1:30", track.DurationText);
        Assert.Throws<ArgumentNullException>(() => track.Info = null!);
    }

    [Fact]
    public void Track_IsCurrentの通知()
    {
        var track = new Track("a.mp3");
        PropertyChangedEventArgs? args = null;
        track.PropertyChanged += (_, e) => args = e;
        track.IsCurrent = true;
        Assert.Equal(nameof(Track.IsCurrent), args?.PropertyName);
        Assert.True(track.IsCurrent);
    }

    [Theory]
    [InlineData("a.mp3", true)]
    [InlineData("a.WAV", true)]
    [InlineData("a.flac", true)]
    [InlineData("a.aac", true)]
    [InlineData("a.m4a", true)]
    [InlineData("a.wma", true)]
    [InlineData("a.aiff", true)]
    [InlineData("a.aif", true)]
    [InlineData("a.txt", false)]
    [InlineData("a", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void SupportedFormats_IsAudio(string? path, bool expected) =>
        Assert.Equal(expected, SupportedFormats.IsAudio(path));

    [Theory]
    [InlineData("a.m3u", true)]
    [InlineData("a.M3U8", true)]
    [InlineData("a.mp3", false)]
    [InlineData(" ", false)]
    public void SupportedFormats_IsPlaylist(string? path, bool expected) =>
        Assert.Equal(expected, SupportedFormats.IsPlaylist(path));

    [Fact]
    public void SupportedFormats_絞り込みに全拡張子を含む()
    {
        foreach (string ext in SupportedFormats.Extensions)
        {
            Assert.Contains("*" + ext, SupportedFormats.AudioFilter);
        }

        Assert.Contains("*.m3u8", SupportedFormats.PlaylistFilter);
    }
}
