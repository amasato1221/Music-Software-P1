namespace MusicSoftware.Core.FileOpen;

/// <summary>ドロップされたファイルを種類ごとに分けた結果。</summary>
/// <param name="Projects">シーケンサーの曲ファイル（.msproj）</param>
/// <param name="Audio">音声ファイル（フォルダは中の音声ファイルを下の階層まで、名前の順に）</param>
/// <param name="Others">それ以外（読めなかったフォルダも含む）</param>
public sealed record DroppedFileSet(IReadOnlyList<string> Projects, IReadOnlyList<string> Audio, IReadOnlyList<string> Others)
{
    /// <summary>
    /// 受け取れる種類のファイルがなかったときのメッセージ（音声ファイルだけを受け取る画面で使う）。
    /// 曲ファイルを先に、次にそれ以外のファイルの最初の1つの名前を出す。
    /// </summary>
    public static string UnsupportedMessage(DroppedFileSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        string? first = set.Projects.Concat(set.Others).FirstOrDefault();
        return first is not null
            ? $"ここにはドロップできない種類のファイルです：{Path.GetFileName(first.TrimEnd('\\', '/'))}"
            : "ドロップされたファイルがありません";
    }
}

/// <summary>画面へドロップされたファイルを種類ごとに分ける（シーケンサー・サンプラー・オーディオ編集で共通に使う）。</summary>
public static class DroppedFiles
{
    /// <summary>本物のファイルシステムで分ける。</summary>
    public static DroppedFileSet Split(IEnumerable<string> paths) =>
        Split(paths, Directory.Exists, folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories));

    /// <summary>分ける（テスト用にフォルダの判定と列挙を差し替えられる）。</summary>
    public static DroppedFileSet Split(IEnumerable<string> paths, Func<string, bool> isDirectory, Func<string, IEnumerable<string>> enumerateFiles)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(isDirectory);
        ArgumentNullException.ThrowIfNull(enumerateFiles);
        var projects = new List<string>();
        var audio = new List<string>();
        var others = new List<string>();
        foreach (string path in paths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            if (isDirectory(path))
            {
                try
                {
                    audio.AddRange(enumerateFiles(path).Where(FileKinds.IsAudio).Order(StringComparer.OrdinalIgnoreCase));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    others.Add(path);
                }
            }
            else if (FileKinds.IsProject(path))
            {
                projects.Add(path);
            }
            else if (FileKinds.IsAudio(path))
            {
                audio.Add(path);
            }
            else
            {
                others.Add(path);
            }
        }

        return new DroppedFileSet(projects, audio, others);
    }
}
