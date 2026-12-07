using MusicSoftware.Core.Logging;
using MusicSoftware.Synth.Engine;

namespace MusicSoftware.Synth.Presets;

/// <summary>プリセット保存の結果</summary>
public enum PresetSaveResult
{
    /// <summary>保存した</summary>
    Saved,

    /// <summary>名前が使えない（空、長すぎる、ファイル名に使えない文字）</summary>
    InvalidName,

    /// <summary>初期プリセットと同じ名前</summary>
    BuiltInName,

    /// <summary>同じ名前のプリセットがある（上書きの確認が必要）</summary>
    AlreadyExists,

    /// <summary>書き込みに失敗した</summary>
    Failed,
}

/// <summary>
/// プリセットの保管場所。初期プリセット（組み込み）と、利用者のプリセット（フォルダ内の *.json）をまとめて扱う。
/// 置き場所は通常 %APPDATA%\MusicSoftwareP1\presets\synth\。
/// </summary>
public sealed class PresetRepository : IPresetSource
{
    /// <summary>プリセット名の最大文字数</summary>
    public const int MaxNameLength = 40;

    private const string Extension = ".json";

    /// <summary>名前に使えない文字（Windows のファイル名に使えない文字を、どの OS でも禁止する）</summary>
    private static readonly char[] InvalidNameChars = Path.GetInvalidFileNameChars()
        .Concat(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' })
        .Distinct()
        .ToArray();

    private readonly string _directory;
    private readonly IAppLogger? _logger;
    private readonly IPresetFileSystem _files;
    private volatile string[] _names = Array.Empty<string>();

    /// <summary>作成し、一覧を読み込む。</summary>
    /// <param name="directory">利用者のプリセットを置くフォルダ（なければ保存時に作る）</param>
    /// <param name="logger">ログ（null ならログを出さない）</param>
    public PresetRepository(string directory, IAppLogger? logger = null)
        : this(directory, logger, PhysicalPresetFileSystem.Instance)
    {
    }

    /// <summary>ファイル操作を指定して作成する（テスト用）。</summary>
    internal PresetRepository(string directory, IAppLogger? logger, IPresetFileSystem files)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException("プリセットのフォルダが空です。", nameof(directory));
        }

        _directory = directory;
        _logger = logger;
        _files = files;
        Refresh();
    }

    /// <summary>利用者のプリセットを置くフォルダ</summary>
    public string Directory => _directory;

    /// <inheritdoc />
    public IReadOnlyList<string> Names => _names;

    /// <summary>初期プリセットかどうか。</summary>
    public static bool IsBuiltIn(string name) => BuiltInPresets.Contains(name);

    /// <summary>
    /// 名前を整える（前後の空白を除く）。使えない名前なら null。
    /// </summary>
    public static string? NormalizeName(string? name)
    {
        string trimmed = (name ?? string.Empty).Trim();
        bool invalid = trimmed.Length == 0
            || trimmed.Length > MaxNameLength
            || trimmed.IndexOfAny(InvalidNameChars) >= 0
            || trimmed.StartsWith('.');
        return invalid ? null : trimmed;
    }

    /// <summary>フォルダを読み直して一覧を作り直す。</summary>
    public void Refresh()
    {
        var names = new List<string>(BuiltInPresets.Names);
        try
        {
            if (_files.DirectoryExists(_directory))
            {
                names.AddRange(_files.EnumerateFiles(_directory, "*" + Extension)
                    .Select(Path.GetFileNameWithoutExtension)
                    .OfType<string>()
                    .Where(n => NormalizeName(n) == n && !IsBuiltIn(n))
                    .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.Warn("シンセのプリセットのフォルダを読めませんでした", ex);
        }

        _names = names.ToArray();
    }

    /// <inheritdoc />
    public SynthPatch? Find(string name)
    {
        SynthPatch? builtIn = BuiltInPresets.Create(name);
        if (builtIn is not null)
        {
            return builtIn;
        }

        string? normalized = NormalizeName(name);
        if (normalized is null)
        {
            return null;
        }

        string path = PathOf(normalized);
        try
        {
            if (!_files.FileExists(path))
            {
                return null;
            }

            SynthPatch? patch = PatchSerializer.FromJson(_files.ReadAllText(path));
            if (patch is null)
            {
                _logger?.Warn($"シンセのプリセット「{normalized}」が壊れているため読めませんでした");
            }

            return patch;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.Warn($"シンセのプリセット「{normalized}」を読めませんでした", ex);
            return null;
        }
    }

    /// <summary>利用者のプリセットとして保存する。</summary>
    /// <param name="name">名前</param>
    /// <param name="patch">音色</param>
    /// <param name="overwrite">同じ名前があれば上書きするか</param>
    public PresetSaveResult Save(string name, SynthPatch patch, bool overwrite)
    {
        ArgumentNullException.ThrowIfNull(patch);
        string? normalized = NormalizeName(name);
        if (normalized is null)
        {
            return PresetSaveResult.InvalidName;
        }

        if (IsBuiltIn(normalized))
        {
            return PresetSaveResult.BuiltInName;
        }

        string path = PathOf(normalized);
        try
        {
            if (!overwrite && _files.FileExists(path))
            {
                return PresetSaveResult.AlreadyExists;
            }

            _files.CreateDirectory(_directory);
            _files.WriteAllText(path, PatchSerializer.ToJson(patch));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.Error($"シンセのプリセット「{normalized}」を保存できませんでした", ex);
            return PresetSaveResult.Failed;
        }

        Refresh();
        return PresetSaveResult.Saved;
    }

    /// <summary>利用者のプリセットを削除する。初期プリセット・ないもの・削除に失敗したものは false。</summary>
    public bool Delete(string name)
    {
        string? normalized = NormalizeName(name);
        if (normalized is null || IsBuiltIn(normalized))
        {
            return false;
        }

        string path = PathOf(normalized);
        try
        {
            if (!_files.FileExists(path))
            {
                return false;
            }

            _files.DeleteFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.Error($"シンセのプリセット「{normalized}」を削除できませんでした", ex);
            return false;
        }

        Refresh();
        return true;
    }

    private string PathOf(string normalizedName) => Path.Combine(_directory, normalizedName + Extension);
}
