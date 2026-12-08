using System.Text.Json;
using MusicSoftware.Core.Logging;

namespace MusicSoftware.Browser.Library;

/// <summary>
/// 保存データの読み書き。壊れていたら library.broken.json に写して空から始める。
/// </summary>
public sealed class AssetLibraryStore
{
    /// <summary>ファイル名</summary>
    public const string FileName = "library.json";

    /// <summary>壊れていたときに写すファイル名</summary>
    public const string BrokenFileName = "library.broken.json";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly IAppLogger? _logger;
    private readonly Func<string, string> _readText;

    /// <summary>作成する。</summary>
    /// <param name="directory">置き場所（通常 %APPDATA%\MusicSoftwareP1\browser）</param>
    /// <param name="logger">ログ</param>
    /// <param name="readText">ファイルの読み込み（確認用に差し替える。null なら File.ReadAllText）</param>
    public AssetLibraryStore(string directory, IAppLogger? logger = null, Func<string, string>? readText = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = directory;
        _logger = logger;
        _readText = readText ?? File.ReadAllText;
    }

    /// <summary>置き場所</summary>
    public string Directory { get; }

    /// <summary>ファイルの場所</summary>
    public string FilePath => Path.Combine(Directory, FileName);

    /// <summary>読み込む。ないとき・読めないときは空のデータを返す。</summary>
    public AssetLibraryData Load()
    {
        if (!File.Exists(FilePath))
        {
            return new AssetLibraryData();
        }

        try
        {
            string json = _readText(FilePath);
            AssetLibraryData? data = JsonSerializer.Deserialize<AssetLibraryData>(json, Options);
            return Normalize(data);
        }
        catch (JsonException ex)
        {
            _logger?.Warn("素材ブラウザのデータが壊れていたため、空から始めます", ex);
            TryKeepBroken();
            return new AssetLibraryData();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.Warn("素材ブラウザのデータを読めませんでした", ex);
            return new AssetLibraryData();
        }
    }

    /// <summary>保存する（一時ファイルに書いてから置き換える）。失敗したら false。</summary>
    public bool Save(AssetLibraryData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        string temp = FilePath + ".tmp";
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(temp, JsonSerializer.Serialize(data, Options));
            File.Move(temp, FilePath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.Error("素材ブラウザのデータを保存できませんでした", ex);
            return false;
        }
    }

    private static AssetLibraryData Normalize(AssetLibraryData? data)
    {
        // JSON に null が書かれていても使えるようにし、キーの大文字・小文字を区別しない辞書に入れ直す
        var result = new AssetLibraryData { Version = data?.Version ?? 1 };
        foreach (string folder in data?.Folders ?? new List<string>())
        {
            if (!string.IsNullOrWhiteSpace(folder))
            {
                result.Folders.Add(folder);
            }
        }

        result.Items = new Dictionary<string, AssetMetadata>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, AssetMetadata? meta) in data?.Items ?? new Dictionary<string, AssetMetadata>())
        {
            if (meta is not null)
            {
                meta.Tags ??= new List<string>();
                result.Items[key] = meta;
            }
        }

        return result;
    }

    private void TryKeepBroken()
    {
        try
        {
            File.Copy(FilePath, Path.Combine(Directory, BrokenFileName), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.Warn("壊れたデータの控えを作れませんでした", ex);
        }
    }
}
