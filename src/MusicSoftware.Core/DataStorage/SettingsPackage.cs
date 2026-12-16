using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MusicSoftware.Core.DataStorage;

/// <summary>設定のまとめ（.zip）を読めないときの理由。メッセージはそのまま画面に出せる文。</summary>
public sealed class SettingsPackageException : Exception
{
    /// <summary>作成する。</summary>
    public SettingsPackageException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>設定のまとめの中身の情報。</summary>
/// <param name="AppVersion">書き出したアプリの版</param>
/// <param name="CreatedLocal">書き出した日時（その PC の時刻）。読めなければ null</param>
/// <param name="HasSettings">設定（settings.json）が入っているか</param>
/// <param name="FileCount">音色・キットのファイルの数</param>
public sealed record SettingsPackageInfo(string AppVersion, DateTime? CreatedLocal, bool HasSettings, int FileCount);

/// <summary>
/// 設定・キー割り当て・音色・キットを 1 つの .zip にまとめる／読む（Issue #183）。
/// 中身は manifest.json（形式の版など）、settings.json（<see cref="SettingsJsonRules.ForExport"/> 済み）、
/// files/ の下に設定のフォルダ（%APPDATA%\MusicSoftwareP1 など）の presets/・drums/・samples/ をそのまま入れる。
/// </summary>
public static class SettingsPackage
{
    /// <summary>形式の版（中身の決まりを変えたら上げる）</summary>
    public const int FormatVersion = 1;

    /// <summary>まとめの説明ファイル</summary>
    public const string ManifestEntry = "manifest.json";

    /// <summary>設定のファイル</summary>
    public const string SettingsEntry = "settings.json";

    /// <summary>音色・キットを入れるフォルダ</summary>
    public const string FilesPrefix = "files/";

    /// <summary>持ち出す設定のフォルダの中のフォルダ（シンセ・エフェクトの音色、ドラム、サンプラーのキット）</summary>
    public static IReadOnlyList<string> IncludedFolders { get; } = new[] { "presets", "drums", "samples" };

    /// <summary>ファイルの選択画面の絞り込み</summary>
    public const string DialogFilter = "設定のまとめ (*.zip)|*.zip";

    /// <summary>読み込めるファイルの数の上限（壊れた・別の .zip を誤って選んだときに止めるため）</summary>
    public const int MaxEntries = 20000;

    /// <summary>読み込める展開後の大きさの上限（8 GB）</summary>
    public const long MaxTotalBytes = 8L * 1024 * 1024 * 1024;

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    /// <summary>書き出すときの既定のファイル名</summary>
    /// <param name="todayLocal">今日の日付</param>
    public static string DefaultFileName(DateTime todayLocal) =>
        "MusicSoftwareP1_設定_" + todayLocal.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".zip";

    /// <summary>
    /// 書き出す。一時ファイルに書いてから置き換える。
    /// </summary>
    /// <param name="settingsFolder">設定のフォルダ（AppPaths.RoamingData）</param>
    /// <param name="settings">今の settings.json（null ならファイルを入れない）</param>
    /// <param name="zipPath">書き出す先</param>
    /// <param name="appVersion">アプリの版</param>
    /// <param name="nowLocal">今の時刻</param>
    /// <returns>入れた音色・キットのファイルの数</returns>
    public static int Export(string settingsFolder, JsonObject? settings, string zipPath, string appVersion, DateTime nowLocal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
        string temp = zipPath + ".tmp";
        int count = 0;
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                var manifest = new JsonObject
                {
                    ["format"] = FormatVersion,
                    ["appVersion"] = appVersion,
                    ["created"] = nowLocal.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
                };
                WriteText(zip, ManifestEntry, manifest.ToJsonString(WriteOptions));
                if (settings is not null)
                {
                    WriteText(zip, SettingsEntry, SettingsJsonRules.ForExport(settings).ToJsonString(WriteOptions));
                }

                foreach (string name in IncludedFolders)
                {
                    string folder = Path.Combine(settingsFolder, name);
                    if (!Directory.Exists(folder))
                    {
                        continue;
                    }

                    foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                    {
                        string relative = Path.GetRelativePath(settingsFolder, file).Replace('\\', '/');
                        zip.CreateEntryFromFile(file, FilesPrefix + relative, CompressionLevel.Optimal);
                        count++;
                    }
                }
            }

            File.Move(temp, zipPath, overwrite: true);
            return count;
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    /// <summary>
    /// 読み込めるか確かめ、中身の情報を返す。
    /// </summary>
    /// <param name="zipPath">設定のまとめ</param>
    /// <exception cref="SettingsPackageException">読めない・このアプリの設定のまとめではない・新しすぎる</exception>
    public static SettingsPackageInfo Inspect(string zipPath) => Inspect(zipPath, MaxEntries, MaxTotalBytes);

    /// <summary>上限を変えて確かめる（テスト用）。</summary>
    internal static SettingsPackageInfo Inspect(string zipPath, int maxEntries, long maxTotalBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            return Inspect(zip, maxEntries, maxTotalBytes);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
        {
            throw new SettingsPackageException("ファイルを読めませんでした。このアプリで書き出した設定のまとめ（.zip）を選んでください。", ex);
        }
    }

    /// <summary>
    /// 確かめてから、フォルダへ取り出す（manifest.json・settings.json・files/ の下）。取り出す先の中身は先に消す。
    /// </summary>
    /// <param name="zipPath">設定のまとめ</param>
    /// <param name="destination">取り出す先</param>
    /// <exception cref="SettingsPackageException">読めない・このアプリの設定のまとめではない・新しすぎる</exception>
    public static SettingsPackageInfo ExtractTo(string zipPath, string destination)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            SettingsPackageInfo info = Inspect(zip, MaxEntries, MaxTotalBytes);
            if (Directory.Exists(destination))
            {
                Directory.Delete(destination, recursive: true);
            }

            Directory.CreateDirectory(destination);
            string root = FolderUsageCalculator.Normalize(destination);
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (IsFolderEntry(entry))
                {
                    continue;
                }

                // Inspect で、.. ・絶対パス・\ ・: を含まない決まった名前だけと確かめてあるので、取り出す先の外には出ない
                string target = Path.Combine(root, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
            }

            return info;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
        {
            throw new SettingsPackageException("設定のまとめを取り出せませんでした。", ex);
        }
    }

    /// <summary>
    /// zip の中の名前が、入れてよい名前か（manifest.json・settings.json・files/presets|drums|samples/ の下で、.. や絶対パスを含まない）。
    /// </summary>
    /// <param name="name">zip の中の名前（区切りは /）</param>
    public static bool IsAllowedEntryName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Contains('\\') || name.Contains(':') || name.StartsWith('/'))
        {
            return false;
        }

        if (name is ManifestEntry or SettingsEntry)
        {
            return true;
        }

        string[] parts = name.Split('/');
        return parts.Length >= 3
            && parts[0] + "/" == FilesPrefix
            && IncludedFolders.Contains(parts[1])
            && parts.Skip(1).All(p => p.Length > 0 && p != "." && p != "..");
    }

    private static SettingsPackageInfo Inspect(ZipArchive zip, int maxEntries, long maxTotalBytes)
    {
        ZipArchiveEntry manifestEntry = zip.GetEntry(ManifestEntry)
            ?? throw new SettingsPackageException("このアプリで書き出した設定のまとめではありません（manifest.json がありません）。");
        JsonObject manifest;
        using (var reader = new StreamReader(manifestEntry.Open()))
        {
            manifest = JsonNode.Parse(reader.ReadToEnd()) as JsonObject
                ?? throw new SettingsPackageException("設定のまとめの説明（manifest.json）が読めません。");
        }

        int format = manifest["format"] is JsonValue f && f.TryGetValue(out int v) ? v : 0;
        if (format <= 0)
        {
            throw new SettingsPackageException("設定のまとめの説明（manifest.json）が読めません。");
        }

        if (format > FormatVersion)
        {
            throw new SettingsPackageException("新しい版のアプリで書き出した設定のまとめです。アプリを更新してから読み込んでください。");
        }

        if (zip.Entries.Count > maxEntries)
        {
            throw new SettingsPackageException("ファイルの数が多すぎるため読み込めません。");
        }

        long total = 0;
        int files = 0;
        bool hasSettings = false;
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            if (IsFolderEntry(entry))
            {
                continue;
            }

            if (!IsAllowedEntryName(entry.FullName))
            {
                throw new SettingsPackageException($"設定のまとめに、読み込めないファイル（{entry.FullName}）が入っています。");
            }

            total += entry.Length;
            if (total > maxTotalBytes)
            {
                throw new SettingsPackageException("中身が大きすぎるため読み込めません。");
            }

            if (entry.FullName == SettingsEntry)
            {
                hasSettings = true;
            }
            else if (entry.FullName.StartsWith(FilesPrefix, StringComparison.Ordinal))
            {
                files++;
            }
        }

        string appVersion = manifest["appVersion"] is JsonValue a && a.TryGetValue(out string? s) && !string.IsNullOrWhiteSpace(s) ? s : "不明";
        DateTime? created = manifest["created"] is JsonValue c && c.TryGetValue(out string? t)
            && DateTime.TryParseExact(t, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed)
            ? parsed
            : null;
        return new SettingsPackageInfo(appVersion, created, hasSettings, files);
    }

    private static bool IsFolderEntry(ZipArchiveEntry entry) => entry.FullName.EndsWith('/');

    private static void WriteText(ZipArchive zip, string name, string text)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(text);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 一時ファイルが残っても続ける
        }
    }
}
