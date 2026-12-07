using System.Text.Json;
using MusicSoftware.Recorder.Platform;

namespace MusicSoftware.Recorder.Effects;

/// <summary>エフェクトのプリセットをフォルダ内の JSON ファイルとして保存・読み込みする。</summary>
public sealed class EffectPresetStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly char[] InvalidNameChars = "\\/:*?\"<>|".ToCharArray();

    private readonly IRecorderFileSystem _files;

    /// <summary>作成する。</summary>
    public EffectPresetStore(IRecorderFileSystem files, string folder)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        Folder = folder ?? throw new ArgumentNullException(nameof(folder));
    }

    /// <summary>保存先フォルダ</summary>
    public string Folder { get; }

    /// <summary>プリセット名として使えるか調べる。使えない場合は理由、使える場合は null。</summary>
    public static string? ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "プリセット名を入力してください。";
        }

        if (name.IndexOfAny(InvalidNameChars) >= 0 || name.Any(char.IsControl))
        {
            return "プリセット名に次の文字は使えません: \\ / : * ? \" < > |";
        }

        return null;
    }

    /// <summary>保存されているプリセット名の一覧（名前順）。フォルダがなければ空。</summary>
    public IReadOnlyList<string> List()
    {
        if (!_files.DirectoryExists(Folder))
        {
            return Array.Empty<string>();
        }

        return _files.EnumerateFiles(Folder, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Order(StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>あるかどうか。</summary>
    public bool Exists(string name) => _files.FileExists(PathOf(name));

    /// <summary>読み込む。ない・壊れている場合は null。</summary>
    public EffectPreset? Load(string name)
    {
        string path = PathOf(name);
        if (!_files.FileExists(path))
        {
            return null;
        }

        try
        {
            EffectPreset? preset = JsonSerializer.Deserialize<EffectPreset>(_files.ReadAllText(path), JsonOptions);
            if (preset is null)
            {
                return null;
            }

            preset.Name = name;
            return preset;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>保存する（同名は上書き）。名前が使えない場合は ArgumentException。</summary>
    public void Save(EffectPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        string? error = ValidateName(preset.Name);
        if (error is not null)
        {
            throw new ArgumentException(error, nameof(preset));
        }

        _files.CreateDirectory(Folder);
        _files.WriteAllText(PathOf(preset.Name), JsonSerializer.Serialize(preset, JsonOptions));
    }

    /// <summary>削除する。なければ何もしない。</summary>
    public void Delete(string name)
    {
        string path = PathOf(name);
        if (_files.FileExists(path))
        {
            _files.Delete(path);
        }
    }

    private string PathOf(string name) => Path.Combine(Folder, name.Trim() + ".json");
}
