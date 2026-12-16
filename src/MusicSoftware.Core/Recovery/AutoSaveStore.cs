using System.Text.Json;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Util;

namespace MusicSoftware.Core.Recovery;

/// <summary>
/// 復元用コピーの置き場所（Windows は %LOCALAPPDATA%\MusicSoftwareP1\autosave）。
/// 1つの作業ごとに「中身のファイル」と「説明ファイル（*.autosave.json）」の2つを置く。
/// ファイル名にプロセス番号を入れるので、同時に起動した別のウィンドウのコピーとはぶつからない。
/// </summary>
public sealed class AutoSaveStore
{
    /// <summary>説明ファイルの末尾</summary>
    public const string MetaSuffix = ".autosave.json";

    /// <summary>書きかけのファイルの末尾（書き終わってから名前を変える）</summary>
    internal const string TempSuffix = ".tmp";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly IFileOperations _files;
    private readonly IAppLogger _logger;

    /// <summary>作成する。</summary>
    /// <param name="folder">置き場所のフォルダ（なければ書くときに作る）</param>
    /// <param name="logger">ログ（null なら記録しない）</param>
    public AutoSaveStore(string folder, IAppLogger? logger = null)
        : this(folder, logger, FileOperations.Instance)
    {
    }

    internal AutoSaveStore(string folder, IAppLogger? logger, IFileOperations files)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new ArgumentException("フォルダが空です。", nameof(folder));
        }

        Folder = folder;
        _logger = logger ?? NullLogger.Instance;
        _files = files;
    }

    /// <summary>置き場所のフォルダ</summary>
    public string Folder { get; }

    /// <summary>
    /// 復元用コピーを書く（前回の同じ作業のコピーは置き換える）。
    /// 途中で失敗しても前回のコピーが壊れないよう、書きかけのファイルに書いてから名前を変える。
    /// </summary>
    public void Write(ProcessIdentity owner, string sourceId, string sourceName, AutoSaveSnapshot snapshot, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(snapshot);
        string baseName = BaseName(owner, sourceId);
        string dataPath = Path.Combine(Folder, baseName + snapshot.Extension);
        string metaPath = Path.Combine(Folder, baseName + MetaSuffix);
        var meta = new AutoSaveMeta
        {
            SourceId = sourceId,
            SourceName = sourceName,
            OriginalPath = snapshot.OriginalPath,
            SavedUtc = nowUtc,
            ProcessId = owner.ProcessId,
            ProcessStartedUtc = owner.StartedUtc,
            DataFile = Path.GetFileName(dataPath),
        };

        _files.CreateDirectory(Folder);
        WriteReplacing(dataPath, snapshot.Content);
        WriteReplacing(metaPath, JsonSerializer.Serialize(meta, JsonOptions));
    }

    /// <summary>このプロセスが書いたその作業の復元用コピー（書きかけのファイルも含む）を消す（なければ何もしない）。</summary>
    public void Delete(ProcessIdentity owner, string sourceId)
    {
        ArgumentNullException.ThrowIfNull(owner);
        List<string> paths;
        try
        {
            paths = _files.EnumerateFiles(Folder, BaseName(owner, sourceId) + ".*").ToList();
        }
        catch (DirectoryNotFoundException)
        {
            return;
        }

        foreach (string path in paths)
        {
            _files.Delete(path);
        }
    }

    /// <summary>
    /// 復元できる作業の一覧（新しい順）。まだ動いているアプリ（同時に開いている別のウィンドウや、自分自身）が書いたもの、
    /// 説明ファイルが壊れているもの、中身のファイルがないものは除く。
    /// </summary>
    /// <param name="isOwnerAlive">書いたアプリがまだ動いているかを調べる関数（通常は <see cref="ProcessIdentity.IsAlive"/>）</param>
    public IReadOnlyList<RecoveryItem> FindRecoverable(Func<ProcessIdentity, bool> isOwnerAlive)
    {
        ArgumentNullException.ThrowIfNull(isOwnerAlive);
        var items = new List<RecoveryItem>();
        IEnumerable<string> metaFiles;
        try
        {
            metaFiles = _files.EnumerateFiles(Folder, "*" + MetaSuffix).ToList();
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException)
        {
            return items;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("自動保存のフォルダを読めませんでした", ex);
            return items;
        }

        foreach (string metaPath in metaFiles)
        {
            if (TryReadMeta(metaPath) is not { } meta)
            {
                continue;
            }

            var owner = new ProcessIdentity(meta.ProcessId, meta.ProcessStartedUtc);
            string dataPath = Path.Combine(Folder, meta.DataFile!);
            if (isOwnerAlive(owner) || !_files.Exists(dataPath))
            {
                continue;
            }

            items.Add(new RecoveryItem(meta.SourceId!, meta.SourceName ?? meta.SourceId!, meta.OriginalPath, meta.SavedUtc, owner, dataPath, metaPath));
        }

        return items.OrderByDescending(i => i.SavedUtc).ToList();
    }

    /// <summary>復元用コピーの中身を読む。</summary>
    public string ReadContent(RecoveryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _files.ReadAllText(item.DataPath);
    }

    /// <summary>復元用コピーを捨てる（中身と説明ファイルを消す）。</summary>
    public void Discard(RecoveryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        DeleteIfExists(item.DataPath);
        DeleteIfExists(item.MetaPath);
    }

    /// <summary>ファイル名の共通部分（ID に使えない文字は _ にする）</summary>
    internal static string BaseName(ProcessIdentity owner, string sourceId)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string safeId = new(sourceId.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return $"{safeId}-{owner.ProcessId}";
    }

    private void WriteReplacing(string path, string content)
    {
        string temp = path + TempSuffix;
        _files.WriteAllText(temp, content);
        _files.Move(temp, path);
    }

    private void DeleteIfExists(string path)
    {
        if (_files.Exists(path))
        {
            _files.Delete(path);
        }
    }

    /// <summary>説明ファイルを読む。読めない・壊れている・必要な項目がない場合は null。</summary>
    private AutoSaveMeta? TryReadMeta(string metaPath)
    {
        try
        {
            AutoSaveMeta? meta = JsonSerializer.Deserialize<AutoSaveMeta>(_files.ReadAllText(metaPath));
            if (meta is null || string.IsNullOrEmpty(meta.SourceId) || string.IsNullOrEmpty(meta.DataFile))
            {
                _logger.Warn($"自動保存の説明ファイルに必要な項目がありません: {Path.GetFileName(metaPath)}");
                return null;
            }

            return meta;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.Warn($"自動保存の説明ファイルを読めませんでした: {Path.GetFileName(metaPath)}", ex);
            return null;
        }
    }

    /// <summary>説明ファイルの中身。</summary>
    internal sealed class AutoSaveMeta
    {
        public string? SourceId { get; set; }

        public string? SourceName { get; set; }

        public string? OriginalPath { get; set; }

        public DateTime SavedUtc { get; set; }

        public int ProcessId { get; set; }

        public DateTime ProcessStartedUtc { get; set; }

        public string? DataFile { get; set; }
    }
}
