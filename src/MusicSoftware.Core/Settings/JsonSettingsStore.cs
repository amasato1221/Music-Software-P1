using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Util;

namespace MusicSoftware.Core.Settings;

/// <summary>
/// 設定を1つの JSON ファイルに保存する。最上位のキーが区画名。
/// 書き込みは一時ファイルに書いてから置き換える（途中で落ちても壊れにくくする）。
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _filePath;
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private readonly IFileOperations _files;
    private JsonObject _root;

    /// <summary>作成し、ファイルがあれば読み込む。</summary>
    public JsonSettingsStore(string filePath, IAppLogger? logger = null)
        : this(filePath, logger, FileOperations.Instance)
    {
    }

    /// <summary>ファイル操作を差し替えて作成する（テスト用）。</summary>
    internal JsonSettingsStore(string filePath, IAppLogger? logger, IFileOperations files)
    {
        _files = files;
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("ファイルパスが空です。", nameof(filePath));
        }

        _filePath = filePath;
        _logger = logger ?? NullLogger.Instance;
        _root = ReadRoot();
    }

    /// <inheritdoc />
    public T Load<T>(string section) where T : class, new()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        lock (_lock)
        {
            if (_root[section] is not JsonNode node)
            {
                return new T();
            }

            try
            {
                // JSON の null は上の判定で除いているため、結果が null になることはない
                return node.Deserialize<T>(Options)!;
            }
            catch (JsonException ex)
            {
                _logger.Warn($"設定の区画「{section}」が読めないため既定値を使います", ex);
                return new T();
            }
        }
    }

    /// <inheritdoc />
    public void Save<T>(string section, T value) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        ArgumentNullException.ThrowIfNull(value);
        lock (_lock)
        {
            _root[section] = JsonSerializer.SerializeToNode(value, Options);
        }
    }

    /// <inheritdoc />
    public void Flush()
    {
        string json;
        lock (_lock)
        {
            json = _root.ToJsonString(Options);
        }

        try
        {
            string? directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                _files.CreateDirectory(directory);
            }

            string temp = _filePath + ".tmp";
            _files.WriteAllText(temp, json);
            _files.Move(temp, _filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("設定を保存できませんでした", ex);
        }
    }

    private JsonObject ReadRoot()
    {
        if (!_files.Exists(_filePath))
        {
            return new JsonObject();
        }

        try
        {
            return JsonNode.Parse(_files.ReadAllText(_filePath)) as JsonObject ?? new JsonObject();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // 壊れたファイルは退避して、既定値で起動する
            _logger.Warn("設定ファイルが壊れているため、退避して既定値で起動します", ex);
            try
            {
                _files.Copy(_filePath, _filePath + ".broken");
            }
            catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException)
            {
                // 退避できなくても続行
            }

            return new JsonObject();
        }
    }
}
