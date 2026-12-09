using MusicSoftware.Player.Models;

namespace MusicSoftware.Player.Avalonia;

/// <summary>
/// プレイリストへのドラッグ＆ドロップの決まり（画面から切り離してテストできるようにしたもの。WPF 版と同じ動き）。
/// </summary>
public static class PlayerDrop
{
    /// <summary>
    /// 落とされたファイル・フォルダを、追加する曲のパスにする。
    /// フォルダは中の曲（対応する形式だけ）を下の階層まで名前順に入れ、ファイルはそのまま入れる。
    /// </summary>
    /// <param name="dropped">落とされたパス</param>
    /// <param name="isDirectory">フォルダか調べる処理</param>
    /// <param name="enumerateFiles">フォルダの中のファイル（下の階層も）を返す処理</param>
    public static List<string> ExpandPaths(
        IEnumerable<string> dropped, Func<string, bool> isDirectory, Func<string, IEnumerable<string>> enumerateFiles)
    {
        ArgumentNullException.ThrowIfNull(dropped);
        ArgumentNullException.ThrowIfNull(isDirectory);
        ArgumentNullException.ThrowIfNull(enumerateFiles);
        var files = new List<string>();
        foreach (string path in dropped)
        {
            if (isDirectory(path))
            {
                files.AddRange(enumerateFiles(path).Where(SupportedFormats.IsAudio).Order(StringComparer.OrdinalIgnoreCase));
            }
            else
            {
                files.Add(path);
            }
        }

        return files;
    }

    /// <summary>本物のファイルシステムで <see cref="ExpandPaths(IEnumerable{string}, Func{string, bool}, Func{string, IEnumerable{string}})"/> を行う。</summary>
    public static List<string> ExpandPaths(IEnumerable<string> dropped) =>
        ExpandPaths(dropped, Directory.Exists, folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories));

    /// <summary>
    /// 曲を並べ替えるときの移動先。落とした行がなければ（一覧の空いた所）最後へ。
    /// </summary>
    public static int TargetIndex(IList<Track> tracks, Track? target)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        return target is null ? tracks.Count - 1 : tracks.IndexOf(target);
    }

    /// <summary>
    /// ドラッグで並べ替えを始めてよいか。左ボタンを押したまま・行の上で押した・絞り込み中でない
    /// （絞り込み中は並びが見た目と違うため）・一定以上動かした、のすべてを満たすときだけ。
    /// </summary>
    public static bool ShouldStartMove(bool leftPressed, bool hasTrack, string searchText, double dx, double dy, double threshold)
    {
        if (!leftPressed || !hasTrack || searchText.Length > 0)
        {
            return false;
        }

        return Math.Abs(dx) >= threshold || Math.Abs(dy) >= threshold;
    }
}
