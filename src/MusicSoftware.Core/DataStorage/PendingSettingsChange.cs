using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using MusicSoftware.Core.Logging;

namespace MusicSoftware.Core.DataStorage;

/// <summary>次の起動で行う設定の変更の種類。</summary>
public enum PendingSettingsKind
{
    /// <summary>なし</summary>
    None,

    /// <summary>初期値に戻す</summary>
    Reset,

    /// <summary>読み込んだ設定のまとめを反映する</summary>
    Import,
}

/// <summary>起動時に変更を反映した結果。</summary>
/// <param name="Kind">反映した変更（なければ None）</param>
/// <param name="Succeeded">うまくいったか</param>
/// <param name="BackupPath">変更前の settings.json のコピー（なければ null）</param>
/// <param name="Message">ステータスバーに出す文（変更がなければ null）</param>
public sealed record PendingSettingsResult(PendingSettingsKind Kind, bool Succeeded, string? BackupPath, string? Message)
{
    /// <summary>変更がなかったとき</summary>
    public static PendingSettingsResult Nothing { get; } = new(PendingSettingsKind.None, true, null, null);
}

/// <summary>
/// 「設定を初期値に戻す」「設定を読み込む」を次の起動で反映する（Issue #183）。
/// 動いている間は各モードが設定を持っていて終了時に書き戻すため、すぐには書き換えず、
/// 設定のフォルダの pending/ に予約だけを置き、次の起動で設定を読む前（<see cref="ApplyAtStartup"/>）に反映する。
/// 反映する前の settings.json は backup/ にコピーを残す。予約は最後にしたもの 1 つだけ。
/// </summary>
public sealed class PendingSettingsChange
{
    /// <summary>予約を置くフォルダ</summary>
    public const string PendingFolderName = "pending";

    /// <summary>初期値に戻す予約の印</summary>
    public const string ResetMarkerName = "reset";

    /// <summary>読み込んだまとめを取り出したフォルダ</summary>
    public const string ImportFolderName = "import";

    /// <summary>変更前の設定のコピーを置くフォルダ</summary>
    public const string BackupFolderName = "backup";

    /// <summary>設定のファイル名</summary>
    public const string SettingsFileName = "settings.json";

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    private readonly string _settingsFolder;
    private readonly IAppLogger _logger;
    private readonly Action<string> _deleteFolder;

    /// <summary>作成する。</summary>
    /// <param name="settingsFolder">設定のフォルダ（AppPaths.RoamingData）</param>
    /// <param name="logger">ログ</param>
    public PendingSettingsChange(string settingsFolder, IAppLogger? logger = null)
        : this(settingsFolder, logger, path => Directory.Delete(path, recursive: true))
    {
    }

    /// <summary>予約のフォルダの消し方を差し替えて作成する（テスト用）。</summary>
    internal PendingSettingsChange(string settingsFolder, IAppLogger? logger, Action<string> deleteFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFolder);
        _settingsFolder = settingsFolder;
        _logger = logger ?? NullLogger.Instance;
        _deleteFolder = deleteFolder;
    }

    private string PendingFolder => Path.Combine(_settingsFolder, PendingFolderName);

    private string ResetMarker => Path.Combine(PendingFolder, ResetMarkerName);

    private string ImportFolder => Path.Combine(PendingFolder, ImportFolderName);

    private string SettingsFile => Path.Combine(_settingsFolder, SettingsFileName);

    /// <summary>今ある予約</summary>
    public PendingSettingsKind Pending =>
        File.Exists(ResetMarker) ? PendingSettingsKind.Reset
        : Directory.Exists(ImportFolder) ? PendingSettingsKind.Import
        : PendingSettingsKind.None;

    /// <summary>初期値に戻す予約をする（読み込みの予約は取り消す）。</summary>
    public void RequestReset()
    {
        Cancel();
        Directory.CreateDirectory(PendingFolder);
        File.WriteAllText(ResetMarker, string.Empty);
    }

    /// <summary>
    /// 設定のまとめを読み込む予約をする（確かめて取り出す。初期値に戻す予約は取り消す）。
    /// </summary>
    /// <param name="zipPath">設定のまとめ</param>
    /// <exception cref="SettingsPackageException">読めない・このアプリの設定のまとめではない・新しすぎる</exception>
    public SettingsPackageInfo RequestImport(string zipPath)
    {
        _ = SettingsPackage.Inspect(zipPath); // 取り出す前に確かめ、だめなら今の予約を残す
        Cancel();
        try
        {
            return SettingsPackage.ExtractTo(zipPath, ImportFolder);
        }
        catch
        {
            Cancel(); // 途中まで取り出したものは残さない
            throw;
        }
    }

    /// <summary>予約を取り消す。</summary>
    public void Cancel()
    {
        if (Directory.Exists(PendingFolder))
        {
            _deleteFolder(PendingFolder);
        }
    }

    /// <summary>
    /// 起動時、設定を読む前に予約を反映する。失敗しても予約は消す（毎回の起動で失敗し続けないため）。
    /// </summary>
    /// <param name="nowLocal">今の時刻（コピーの名前に使う）</param>
    public PendingSettingsResult ApplyAtStartup(DateTime nowLocal)
    {
        PendingSettingsKind kind = Pending;
        if (kind == PendingSettingsKind.None)
        {
            return PendingSettingsResult.Nothing;
        }

        string? backup = null;
        try
        {
            JsonObject current = ReadSettings(SettingsFile) ?? new JsonObject();
            backup = Backup(nowLocal);
            JsonObject next;
            if (kind == PendingSettingsKind.Reset)
            {
                next = SettingsJsonRules.Reset(current);
            }
            else
            {
                JsonObject imported = ReadSettings(Path.Combine(ImportFolder, SettingsPackage.SettingsEntry)) ?? new JsonObject();
                next = SettingsJsonRules.MergeImported(current, imported);
                CopyFiles(Path.Combine(ImportFolder, SettingsPackage.FilesPrefix.TrimEnd('/')), _settingsFolder);
            }

            string temp = SettingsFile + ".tmp";
            File.WriteAllText(temp, next.ToJsonString(WriteOptions));
            File.Move(temp, SettingsFile, overwrite: true);
            _logger.Info(kind == PendingSettingsKind.Reset ? "設定を初期値に戻しました" : "設定のまとめを読み込みました");
            return new PendingSettingsResult(kind, true, backup, kind == PendingSettingsKind.Reset
                ? "設定を初期値に戻しました。"
                : "設定のまとめを読み込みました。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.Error("設定の変更を反映できませんでした", ex);
            return new PendingSettingsResult(kind, false, backup, kind == PendingSettingsKind.Reset
                ? "設定を初期値に戻せませんでした。"
                : "設定のまとめを読み込めませんでした。");
        }
        finally
        {
            TryCancel();
        }
    }

    /// <summary>
    /// 設定のフォルダの settings.json を読む（書き出し用）。ない・壊れている・読めなければ null。
    /// </summary>
    /// <param name="settingsFolder">設定のフォルダ</param>
    /// <param name="logger">ログ</param>
    public static JsonObject? ReadSettingsFile(string settingsFolder, IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFolder);
        try
        {
            return ReadSettings(Path.Combine(settingsFolder, SettingsFileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 書き込み中で開けないときなど
            (logger ?? NullLogger.Instance).Warn("設定を読めませんでした", ex);
            return null;
        }
    }

    private static JsonObject? ReadSettings(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch (JsonException)
        {
            return null; // 壊れた設定は空とみなす（JsonSettingsStore と同じ）
        }
    }

    private string? Backup(DateTime nowLocal)
    {
        if (!File.Exists(SettingsFile))
        {
            return null;
        }

        string folder = Path.Combine(_settingsFolder, BackupFolderName);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "settings-" + nowLocal.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json");
        File.Copy(SettingsFile, path, overwrite: true);
        return path;
    }

    private static void CopyFiles(string from, string to)
    {
        if (!Directory.Exists(from))
        {
            return;
        }

        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private void TryCancel()
    {
        try
        {
            Cancel();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("設定の変更の予約を消せませんでした", ex);
        }
    }
}
