using System.Text.Json;
using System.Text.Json.Serialization;

namespace MusicSoftware.Audio.Separation;

/// <summary>ファイルの大きさと更新日時（同じ曲かどうかを見分ける）。</summary>
/// <param name="Length">大きさ（バイト）</param>
/// <param name="ModifiedUtc">更新日時（UTC）</param>
public sealed record FileStamp(long Length, DateTime ModifiedUtc)
{
    /// <summary>本物のファイルから読む。無い・読めないときは null。</summary>
    public static FileStamp? Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileStamp(info.Length, info.LastWriteTimeUtc) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>
/// 分離の記録（結果のフォルダの separation.json）。どの曲を、いつ、どの細かさで分けたか。
/// </summary>
public sealed record StemResultRecord
{
    /// <summary>記録の形式の版（今は 1）</summary>
    public int Version { get; init; } = 1;

    /// <summary>分離した曲の場所</summary>
    public string SourcePath { get; init; } = string.Empty;

    /// <summary>分離した曲の大きさ（バイト。分からなければ -1）</summary>
    public long SourceLength { get; init; } = -1;

    /// <summary>分離した曲の更新日時（UTC。分からなければ最小値）</summary>
    public DateTime SourceModifiedUtc { get; init; }

    /// <summary>分ける細かさ</summary>
    public StemLayout Layout { get; init; } = StemLayout.Four;

    /// <summary>ボーカルの扱い</summary>
    public StemVocalMode VocalMode { get; init; } = StemVocalMode.Auto;

    /// <summary>分離した日時（UTC）</summary>
    public DateTime SeparatedAtUtc { get; init; }
}

/// <summary>分離済みの結果1つ（一覧に出す）。</summary>
/// <param name="Folder">結果のフォルダ</param>
/// <param name="SongName">曲名（記録があれば分離した曲のファイル名、なければフォルダ名）</param>
/// <param name="SeparatedAtUtc">分離した日時（記録がなければフォルダの更新日時）</param>
/// <param name="Files">パートのファイル</param>
/// <param name="Record">分離の記録（以前の版で分離した結果は null）</param>
public sealed record StemResultEntry(
    string Folder,
    string SongName,
    DateTime SeparatedAtUtc,
    IReadOnlyList<(StemKind Kind, string Path)> Files,
    StemResultRecord? Record)
{
    /// <summary>パートの数</summary>
    public int StemCount => Files.Count;
}

/// <summary>
/// 分離済みの結果の記録と一覧。結果のフォルダに記録（separation.json）を書き、保存先の中から結果を探し、同じ曲を分離済みか確かめる。
/// 画面には依存しない（P1 のプレイヤーと DJ1 が使える）。
/// </summary>
public sealed class StemResultCatalog
{
    /// <summary>記録のファイル名</summary>
    public const string RecordFileName = "separation.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly StemSeparationDependencies _deps;

    /// <summary>作成する。</summary>
    public StemResultCatalog(StemSeparationDependencies deps)
    {
        _deps = deps ?? throw new ArgumentNullException(nameof(deps));
    }

    /// <summary>
    /// 結果のフォルダに記録を書く（曲の大きさ・更新日時が分からなければ -1・最小値で書く）。書けなければ例外。
    /// </summary>
    public StemResultRecord Write(string folder, string sourcePath, StemLayout layout, StemVocalMode vocalMode, DateTime separatedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        FileStamp? stamp = _deps.GetFileStamp(sourcePath);
        var record = new StemResultRecord
        {
            SourcePath = sourcePath,
            SourceLength = stamp?.Length ?? -1,
            SourceModifiedUtc = stamp?.ModifiedUtc ?? DateTime.MinValue,
            Layout = layout,
            VocalMode = vocalMode,
            SeparatedAtUtc = separatedAtUtc,
        };
        using Stream stream = _deps.OpenWrite(Path.Combine(folder, RecordFileName));
        JsonSerializer.Serialize(stream, record, JsonOptions);
        return record;
    }

    /// <summary>結果のフォルダの記録を読む。無い・壊れている・読めないときは null。</summary>
    public StemResultRecord? Read(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string path = Path.Combine(folder, RecordFileName);
        if (!_deps.FileExists(path))
        {
            return null;
        }

        try
        {
            using Stream stream = _deps.OpenRead(path);
            return JsonSerializer.Deserialize<StemResultRecord>(stream, JsonOptions);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>フォルダにある分離済みのファイル（drums.wav など。6パート版の guitar.wav・piano.wav も）を探す。</summary>
    public IReadOnlyList<(StemKind Kind, string Path)> FindStemFiles(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return StemKinds.Six
            .Select(k => (Kind: k, Path: Path.Combine(folder, StemKinds.FileName(k))))
            .Where(f => _deps.FileExists(f.Path))
            .ToList();
    }

    /// <summary>1つのフォルダを結果として読む。パートのファイルが1つも無ければ null。</summary>
    public StemResultEntry? Load(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        folder = Path.TrimEndingDirectorySeparator(folder);
        IReadOnlyList<(StemKind Kind, string Path)> files = FindStemFiles(folder);
        if (files.Count == 0)
        {
            return null;
        }

        StemResultRecord? record = Read(folder);
        string song = record is not null && record.SourcePath.Length > 0
            ? Path.GetFileNameWithoutExtension(record.SourcePath)
            : Path.GetFileName(folder);
        DateTime at = record?.SeparatedAtUtc ?? SafeDirectoryTime(folder);
        return new StemResultEntry(folder, song, at, files, record);
    }

    /// <summary>
    /// 保存先の中（1段下のフォルダ）から分離済みの結果を探す。新しい順。保存先が無い・読めないときは空。
    /// </summary>
    public IReadOnlyList<StemResultEntry> List(string saveFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveFolder);
        if (!_deps.DirectoryExists(saveFolder))
        {
            return Array.Empty<StemResultEntry>();
        }

        List<string> folders;
        try
        {
            folders = _deps.EnumerateDirectories(saveFolder).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<StemResultEntry>();
        }

        return folders
            .Select(Load)
            .OfType<StemResultEntry>()
            .OrderByDescending(e => e.SeparatedAtUtc)
            .ThenBy(e => e.Folder, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 一覧から、同じ曲を同じ細かさで分離した結果を探す（新しいものを先に見る）。無ければ null。
    /// </summary>
    public StemResultEntry? FindSame(IEnumerable<StemResultEntry> entries, string sourcePath, StemLayout layout)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        FileStamp? stamp = _deps.GetFileStamp(sourcePath);
        return entries.FirstOrDefault(e => e.Record is { } r && r.Layout == layout && IsSameSource(r, sourcePath, stamp));
    }

    /// <summary>
    /// 一覧の中に、この曲を（細かさを問わず）分離した結果があるか（プレイリストの「分離済み」の印）。
    /// </summary>
    public bool IsSeparated(IEnumerable<StemResultEntry> entries, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        FileStamp? stamp = _deps.GetFileStamp(sourcePath);
        return entries.Any(e => e.Record is { } r && IsSameSource(r, sourcePath, stamp));
    }

    /// <summary>
    /// 記録の曲と同じ曲か。大きさと更新日時が同じで、場所かファイル名が同じなら同じ曲とみなす
    /// （曲のファイルを別のフォルダへ移しても分かる。中身を変えた曲は別の曲とみなす）。大文字・小文字は区別しない。
    /// </summary>
    internal static bool IsSameSource(StemResultRecord record, string sourcePath, FileStamp? stamp) =>
        stamp is not null
        && record.SourceLength == stamp.Length
        && record.SourceModifiedUtc == stamp.ModifiedUtc
        && (string.Equals(record.SourcePath, sourcePath, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(record.SourcePath), Path.GetFileName(sourcePath), StringComparison.OrdinalIgnoreCase));

    private DateTime SafeDirectoryTime(string folder)
    {
        try
        {
            return _deps.GetDirectoryTimeUtc(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return DateTime.MinValue;
        }
    }
}
