using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>開いたときに探した結果。</summary>
/// <param name="Relocated">絶対パス以外の場所で見つけて、場所を直したクリップの数</param>
/// <param name="Missing">どこにも見つからなかった音声ファイルの場所（保存されていた絶対パス、重複なし）</param>
public sealed record ClipLocateResult(int Relocated, IReadOnlyList<string> Missing);

/// <summary>
/// 音声クリップのファイルを、曲ファイル（.msproj）を別の PC・Mac に移しても見つけられるようにする（Issue #109）。
/// 保存時に曲ファイルからの相対パスを記録し、開くときは
/// ①保存されていた絶対パス ②相対パス ③曲ファイルと同じフォルダ ④「曲名_素材」フォルダ の順に探す。
/// Windows の「C:\…」を Mac で開いた場合も、ファイル名は「\」と「/」の両方で区切って取り出す。
/// </summary>
public static class ClipFileLocator
{
    /// <summary>素材フォルダの名前の後ろに付ける文字（「曲名_素材」）</summary>
    public const string AssetFolderSuffix = "_素材";

    private static readonly char[] Separators = { '/', '\\' };

    /// <summary>曲ファイルのあるフォルダ（絶対パス）。</summary>
    public static string ProjectFolderOf(string projectPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        return Path.GetDirectoryName(Path.GetFullPath(projectPath)) ?? Path.GetFullPath(projectPath);
    }

    /// <summary>素材をまとめるフォルダ（曲ファイルの隣の「曲名_素材」）。</summary>
    public static string AssetFolderOf(string projectPath) =>
        Path.Combine(ProjectFolderOf(projectPath), Path.GetFileNameWithoutExtension(projectPath) + AssetFolderSuffix);

    /// <summary>パスからファイル名を取り出す（「\」と「/」のどちらでも区切る。空・null なら空文字）。</summary>
    public static string FileNameOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        int index = path.LastIndexOfAny(Separators);
        return path[(index + 1)..];
    }

    /// <summary>
    /// 曲ファイルのフォルダから見た相対パス（区切りは「/」）。別のドライブなど相対で表せないときは null。
    /// </summary>
    public static string? MakeRelative(string projectPath, string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string relative = Path.GetRelativePath(ProjectFolderOf(projectPath), Path.GetFullPath(filePath));
        return Path.IsPathRooted(relative) ? null : relative.Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>相対パス（「\」「/」どちらの区切りでもよい）を曲ファイルのフォルダからの絶対パスにする。</summary>
    public static string FromRelative(string projectPath, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        string[] parts = relativePath.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        return Path.GetFullPath(Path.Combine(ProjectFolderOf(projectPath), Path.Combine(parts)));
    }

    /// <summary>
    /// クリップのファイルを探す場所を、探す順に返す（重複なし）。
    /// 曲ファイルの場所が分からない（未保存）ときは保存されていた絶対パスだけ。
    /// </summary>
    public static IReadOnlyList<string> Candidates(AudioClipRegion clip, string? projectPath)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var list = new List<string>();
        if (!string.IsNullOrWhiteSpace(clip.FilePath))
        {
            list.Add(clip.FilePath);
        }

        if (!string.IsNullOrWhiteSpace(projectPath))
        {
            if (!string.IsNullOrWhiteSpace(clip.RelativePath))
            {
                list.Add(FromRelative(projectPath, clip.RelativePath));
            }

            string name = FileNameOf(clip.FilePath);
            if (name.Length > 0)
            {
                list.Add(Path.Combine(ProjectFolderOf(projectPath), name));
                list.Add(Path.Combine(AssetFolderOf(projectPath), name));
            }
        }

        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>クリップのファイルが見つかる場所（見つからなければ null）。</summary>
    /// <param name="clip">クリップ</param>
    /// <param name="projectPath">曲ファイルの場所（未保存なら null）</param>
    /// <param name="exists">ファイルがあるか（null なら <see cref="File.Exists(string)"/>）</param>
    public static string? Resolve(AudioClipRegion clip, string? projectPath, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        return Candidates(clip, projectPath).FirstOrDefault(exists);
    }

    /// <summary>
    /// 全部の音声クリップのファイルを探し、見つかった場所に直す（履歴には残さない）。
    /// どこにもないファイルは場所を変えずに一覧で返す（「ファイルの探し直し」画面に出す）。
    /// </summary>
    public static ClipLocateResult LocateAll(SequencerProject project, string? projectPath, Func<string, bool>? exists = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        int relocated = 0;
        var missing = new List<string>();
        foreach (AudioClipRegion clip in AudioClipsOf(project))
        {
            string? found = Resolve(clip, projectPath, exists);
            if (found is null)
            {
                if (!missing.Contains(clip.FilePath, StringComparer.OrdinalIgnoreCase))
                {
                    missing.Add(clip.FilePath);
                }
            }
            else if (!string.Equals(found, clip.FilePath, StringComparison.Ordinal))
            {
                clip.FilePath = found;
                relocated++;
            }
        }

        return new ClipLocateResult(relocated, missing);
    }

    /// <summary>
    /// 保存の前に、全部の音声クリップの相対パスを保存先から求め直す。
    /// ファイルが今の PC にない、または絶対パスでない場合は、前の相対パスをそのまま残す（移す途中の情報を失わないため）。
    /// </summary>
    public static void UpdateRelativePaths(SequencerProject project, string projectPath, Func<string, bool>? exists = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        exists ??= File.Exists;
        foreach (AudioClipRegion clip in AudioClipsOf(project))
        {
            if (Path.IsPathFullyQualified(clip.FilePath) && exists(clip.FilePath))
            {
                clip.RelativePath = MakeRelative(projectPath, clip.FilePath);
            }
        }
    }

    /// <summary>音声トラックの全部のクリップ。</summary>
    public static IEnumerable<AudioClipRegion> AudioClipsOf(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Tracks.Where(t => t.IsAudio).SelectMany(t => t.Clips);
    }
}
