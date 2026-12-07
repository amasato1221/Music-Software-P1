using System.Globalization;
using System.Text;
using MusicSoftware.Player.Models;

namespace MusicSoftware.Player.Playlist;

/// <summary>M3U / M3U8 の1行分の曲。</summary>
/// <param name="Path">ファイルの絶対パス</param>
/// <param name="Title">#EXTINF に書かれた表示名（なければ null）</param>
public sealed record M3uEntry(string Path, string? Title);

/// <summary>
/// M3U / M3U8 形式のプレイリストの読み書き。文字コードは UTF-8 とする。
/// 保存時、プレイリストと同じフォルダ以下の曲は相対パスで書く。
/// </summary>
public static class M3uPlaylist
{
    private const string Header = "#EXTM3U";
    private const string ExtInf = "#EXTINF:";
    private const string NewLine = "\r\n";

    /// <summary>プレイリストの文字列を読み取る。インターネット上の URL は読み飛ばす。</summary>
    /// <param name="text">ファイルの中身</param>
    /// <param name="playlistDirectory">プレイリストのあるフォルダ（相対パスの基準）</param>
    public static IReadOnlyList<M3uEntry> Parse(string text, string playlistDirectory)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(playlistDirectory);
        var result = new List<M3uEntry>();
        string? pendingTitle = null;

        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim().TrimStart('﻿');
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith(ExtInf, StringComparison.OrdinalIgnoreCase))
            {
                int comma = line.IndexOf(',');
                pendingTitle = comma >= 0 ? line[(comma + 1)..].Trim() : null;
                continue;
            }

            if (line.StartsWith('#'))
            {
                continue;
            }

            string? path = ResolvePath(line, playlistDirectory);
            if (path is not null)
            {
                result.Add(new M3uEntry(path, string.IsNullOrEmpty(pendingTitle) ? null : pendingTitle));
            }

            pendingTitle = null;
        }

        return result;
    }

    /// <summary>プレイリストの文字列を作る。</summary>
    /// <param name="tracks">曲</param>
    /// <param name="playlistPath">保存先のパス（相対パスの基準）</param>
    public static string Serialize(IEnumerable<Track> tracks, string playlistPath)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        ArgumentException.ThrowIfNullOrWhiteSpace(playlistPath);
        string directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(playlistPath))!;   // ファイルの絶対パスなので必ずフォルダがある
        var sb = new StringBuilder();
        sb.Append(Header).Append(NewLine);

        foreach (Track track in tracks)
        {
            int seconds = track.Info.Duration > TimeSpan.Zero ? (int)Math.Round(track.Info.Duration.TotalSeconds) : -1;
            string name = track.Artist.Length > 0 ? $"{track.Artist} - {track.Title}" : track.Title;
            sb.Append(ExtInf).Append(seconds.ToString(CultureInfo.InvariantCulture)).Append(',').Append(name).Append(NewLine);
            sb.Append(ToStoredPath(track.Path, directory)).Append(NewLine);
        }

        return sb.ToString();
    }

    private static string? ResolvePath(string line, string directory)
    {
        if (line.Contains("://", StringComparison.Ordinal))
        {
            // file:/// だけ受け付け、http などは読み飛ばす
            return Uri.TryCreate(line, UriKind.Absolute, out Uri? uri) && uri.IsFile ? uri.LocalPath : null;
        }

        return System.IO.Path.IsPathRooted(line)
            ? line
            : System.IO.Path.GetFullPath(System.IO.Path.Combine(directory, line));
    }

    private static string ToStoredPath(string path, string directory)
    {
        string relative = System.IO.Path.GetRelativePath(directory, path);
        bool inside = !System.IO.Path.IsPathRooted(relative) && !relative.StartsWith("..", StringComparison.Ordinal);
        return inside ? relative : path;
    }
}
