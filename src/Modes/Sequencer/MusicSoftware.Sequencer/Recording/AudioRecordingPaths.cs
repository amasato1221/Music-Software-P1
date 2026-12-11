namespace MusicSoftware.Sequencer.Recording;

/// <summary>シーケンサーで録音した音の保存先を決める（Issue #115）。</summary>
public static class AudioRecordingPaths
{
    /// <summary>曲ファイルの横に作る素材フォルダの名前の後ろに付ける文字（「曲名_素材」）</summary>
    public const string AssetFolderSuffix = "_素材";

    /// <summary>素材フォルダの中の録音の置き場所</summary>
    public const string RecordingSubfolder = "録音";

    /// <summary>
    /// 保存先のフォルダ。曲ファイルを保存済みなら「曲ファイルのフォルダ\曲名_素材\録音」、未保存なら <paramref name="defaultFolder"/>。
    /// </summary>
    /// <param name="projectPath">曲ファイル（未保存なら null か空）</param>
    /// <param name="defaultFolder">未保存のときの置き場所</param>
    public static string Folder(string? projectPath, string defaultFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultFolder);
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            return defaultFolder;
        }

        string dir = Path.GetDirectoryName(Path.GetFullPath(projectPath)) ?? defaultFolder;
        string name = Path.GetFileNameWithoutExtension(projectPath);
        return Path.Combine(dir, name + AssetFolderSuffix, RecordingSubfolder);
    }

    /// <summary>
    /// 保存するファイルの場所。名前は「録音_日時.wav」で、同じ名前があれば「_2」「_3」…を付ける。
    /// </summary>
    /// <param name="projectPath">曲ファイル（未保存なら null か空）</param>
    /// <param name="defaultFolder">未保存のときの置き場所</param>
    /// <param name="now">今の日時</param>
    /// <param name="exists">ファイルがあるか</param>
    public static string Plan(string? projectPath, string defaultFolder, DateTime now, Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(exists);
        string folder = Folder(projectPath, defaultFolder);
        string stem = "録音_" + now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        string path = Path.Combine(folder, stem + ".wav");
        for (int n = 2; exists(path); n++)
        {
            path = Path.Combine(folder, $"{stem}_{n}.wav");
        }

        return path;
    }
}
