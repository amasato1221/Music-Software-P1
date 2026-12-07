using System.Globalization;
using MusicSoftware.Recorder.Platform;

namespace MusicSoftware.Recorder.Library;

/// <summary>録音一覧の1行。</summary>
/// <param name="FilePath">ファイルのパス</param>
/// <param name="FileName">ファイル名（拡張子つき）</param>
/// <param name="Duration">長さ（調べられない場合は null）</param>
/// <param name="SizeBytes">大きさ</param>
/// <param name="Modified">最終更新日時</param>
public sealed record RecordingInfo(string FilePath, string FileName, TimeSpan? Duration, long SizeBytes, DateTime Modified);

/// <summary>名前の変更などで、利用者に知らせるべき理由で失敗したときの例外。</summary>
public sealed class RecordingLibraryException(string message) : Exception(message);

/// <summary>録音フォルダ内のファイル一覧、名前の変更、削除（ごみ箱へ移動）。</summary>
public sealed class RecordingLibrary
{
    /// <summary>一覧に出す拡張子</summary>
    public static IReadOnlyList<string> Extensions { get; } = new[] { ".wav", ".mp3" };

    private static readonly char[] InvalidNameChars = "\\/:*?\"<>|".ToCharArray();

    private readonly IRecorderFileSystem _files;
    private readonly IRecycleBin _recycleBin;
    private readonly Func<string, TimeSpan?> _durationReader;

    /// <summary>作成する。</summary>
    public RecordingLibrary(IRecorderFileSystem files, IRecycleBin recycleBin, Func<string, TimeSpan?> durationReader, string folder)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _recycleBin = recycleBin ?? throw new ArgumentNullException(nameof(recycleBin));
        _durationReader = durationReader ?? throw new ArgumentNullException(nameof(durationReader));
        Folder = folder;
    }

    /// <summary>録音フォルダ</summary>
    public string Folder { get; set; }

    /// <summary>新しい録音の保存先：録音_yyyyMMdd_HHmmss.wav（同名があれば _2 などを付ける）。フォルダがなければ作る。</summary>
    public string CreateNewFilePath(DateTime now)
    {
        _files.CreateDirectory(Folder);
        string baseName = "録音_" + now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        return MakeUniquePath(Folder, baseName, ".wav");
    }

    /// <summary>フォルダ内で重ならないパスを作る（name.ext、name_2.ext、name_3.ext…）。</summary>
    public string MakeUniquePath(string folder, string baseName, string extension)
    {
        string path = Path.Combine(folder, baseName + extension);
        for (int n = 2; _files.FileExists(path); n++)
        {
            path = Path.Combine(folder, $"{baseName}_{n}{extension}");
        }

        return path;
    }

    /// <summary>一覧を取得する（新しい順）。フォルダがなければ空。</summary>
    public IReadOnlyList<RecordingInfo> GetRecordings()
    {
        if (!_files.DirectoryExists(Folder))
        {
            return Array.Empty<RecordingInfo>();
        }

        return _files.EnumerateFiles(Folder, "*")
            .Where(p => Extensions.Contains(Path.GetExtension(p).ToLowerInvariant()))
            .Select(p => new RecordingInfo(p, Path.GetFileName(p), _durationReader(p), _files.GetLength(p), _files.GetLastWriteTime(p)))
            .OrderByDescending(r => r.Modified)
            .ThenBy(r => r.FileName, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>
    /// 名前を変える（拡張子はそのまま）。新しいパスを返す。
    /// 名前が空・使えない文字・同名がある場合は RecordingLibraryException。
    /// </summary>
    public string Rename(string path, string? newName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string extension = Path.GetExtension(path);
        string name = (newName ?? "").Trim();
        if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^extension.Length].TrimEnd();
        }

        if (name.Length == 0)
        {
            throw new RecordingLibraryException("新しい名前を入力してください。");
        }

        if (name.IndexOfAny(InvalidNameChars) >= 0 || name.Any(char.IsControl))
        {
            throw new RecordingLibraryException("名前に次の文字は使えません: \\ / : * ? \" < > |");
        }

        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        string destination = Path.Combine(directory, name + extension);
        if (string.Equals(destination, path, StringComparison.Ordinal))
        {
            return path;
        }

        if (_files.FileExists(destination))
        {
            throw new RecordingLibraryException("同じ名前のファイルがあります。");
        }

        _files.Move(path, destination);
        return destination;
    }

    /// <summary>ごみ箱へ移動する。</summary>
    public void Delete(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _recycleBin.MoveToRecycleBin(path);
    }
}
