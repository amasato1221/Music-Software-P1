using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>素材をまとめた結果。</summary>
/// <param name="Folder">まとめ先のフォルダ（「曲名_素材」）</param>
/// <param name="Copied">コピーしたファイルの数</param>
/// <param name="AlreadyInside">もともとまとめ先にあったファイルの数</param>
/// <param name="Failed">コピーできなかったファイルの名前（見つからない・読めない）。クリップの場所は元のまま</param>
public sealed record ClipCollectResult(string Folder, int Copied, int AlreadyInside, IReadOnlyList<string> Failed);

/// <summary>
/// 「素材をまとめて保存」（Issue #109）。音声クリップのファイルを曲ファイルの隣の「曲名_素材」フォルダへコピーし、
/// クリップの場所をコピー先に直す（履歴には残さない）。同じファイルを使うクリップは1回だけコピーする。
/// まとめ先に同じ名前の別のファイルがあれば「名前 (2).wav」のように番号を付ける。元のファイルは消さない。
/// </summary>
public static class ClipAssetCollector
{
    /// <summary>まとめる。</summary>
    /// <param name="project">曲</param>
    /// <param name="projectPath">曲ファイルの保存先</param>
    /// <param name="copy">ファイルをコピーする処理（null なら上書きしない <see cref="File.Copy(string, string, bool)"/>）</param>
    public static ClipCollectResult Collect(SequencerProject project, string projectPath, Action<string, string>? copy = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        copy ??= (from, to) => File.Copy(from, to, overwrite: false);
        string folder = ClipFileLocator.AssetFolderOf(projectPath);
        var state = new State(folder, copy);
        foreach (AudioClipRegion clip in ClipFileLocator.AudioClipsOf(project))
        {
            if (!state.Map.TryGetValue(clip.FilePath, out string? target))
            {
                target = state.CollectOne(clip.FilePath);
                state.Map[clip.FilePath] = target;
            }

            if (target is not null)
            {
                clip.FilePath = target;
            }
        }

        return new ClipCollectResult(folder, state.Copied, state.AlreadyInside, state.Failed);
    }

    /// <summary>まとめ先で使われていない名前（あれば「名前 (2).拡張子」「名前 (3).拡張子」…）。</summary>
    public static string UniquePath(string folder, string fileName)
    {
        string candidate = Path.Combine(folder, fileName);
        string stem = Path.GetFileNameWithoutExtension(fileName);
        string extension = Path.GetExtension(fileName);
        for (int n = 2; File.Exists(candidate); n++)
        {
            candidate = Path.Combine(folder, $"{stem} ({n}){extension}");
        }

        return candidate;
    }

    private sealed class State(string folder, Action<string, string> copy)
    {
        public Dictionary<string, string?> Map { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Failed { get; } = new();

        public int Copied { get; private set; }

        public int AlreadyInside { get; private set; }

        /// <summary>1ファイルをまとめ、新しい場所を返す（できなければ null）。</summary>
        public string? CollectOne(string source)
        {
            string name = ClipFileLocator.FileNameOf(source);
            if (!File.Exists(source))
            {
                Failed.Add(name);
                return null;
            }

            string full = Path.GetFullPath(source);
            if (string.Equals(Path.GetDirectoryName(full), folder, StringComparison.OrdinalIgnoreCase))
            {
                AlreadyInside++;
                return full;
            }

            try
            {
                Directory.CreateDirectory(folder);
                string target = UniquePath(folder, name);
                copy(full, target);
                Copied++;
                return target;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Failed.Add(name);
                return null;
            }
        }
    }
}
