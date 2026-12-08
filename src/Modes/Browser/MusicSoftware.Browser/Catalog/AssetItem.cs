using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Catalog;

/// <summary>
/// 一覧に出す素材1つ分（読み取った時点の情報）。タグなど利用者が付けた情報は <see cref="Library.AssetLibrary"/> にある。
/// </summary>
public sealed class AssetItem
{
    /// <summary>作成する。</summary>
    public AssetItem(string key, AssetKind detectedKind, string name, string sourceName, string? filePath = null,
        TimeSpan? duration = null, int? bpm = null, IReadOnlyList<string>? autoTags = null, string? previewPreset = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Key = key;
        DetectedKind = detectedKind;
        Name = name;
        SourceName = sourceName ?? "";
        FilePath = filePath;
        Duration = duration;
        Bpm = bpm;
        AutoTags = autoTags ?? Array.Empty<string>();
        PreviewPreset = previewPreset;
    }

    /// <summary>素材を見分けるキー（タグの保存に使う。例："file:C:\…\a.wav"、"synthpreset:名前"）</summary>
    public string Key { get; }

    /// <summary>自動で判定した種類</summary>
    public AssetKind DetectedKind { get; }

    /// <summary>名前（ファイル名は拡張子なし）</summary>
    public string Name { get; }

    /// <summary>場所の名前（例：「録音」「シンセ」「追加フォルダの名前」）</summary>
    public string SourceName { get; }

    /// <summary>音声ファイルの場所（音声以外は null）</summary>
    public string? FilePath { get; }

    /// <summary>長さ（わからないときは null）</summary>
    public TimeSpan? Duration { get; }

    /// <summary>ファイル名から読み取ったテンポ（なければ null）</summary>
    public int? Bpm { get; }

    /// <summary>自動で付くタグ（例：内蔵ドラムの「ドラム」）。利用者は消せない</summary>
    public IReadOnlyList<string> AutoTags { get; }

    /// <summary>試聴に使う楽器の音色名（シンセ音色・キットのとき）</summary>
    public string? PreviewPreset { get; }

    /// <summary>音声ファイル用のキーを作る（大文字・小文字は区別しない）。</summary>
    public static string FileKey(string fullPath) => "file:" + fullPath;

    /// <summary>プリセット・キット用のキーを作る。</summary>
    public static string NamedKey(AssetKind kind, string name) => kind.ToString().ToLowerInvariant() + ":" + name;

    /// <summary>モードから知らされた素材から作る。</summary>
    public static AssetItem FromReference(AssetReference reference, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(reference);
        string key = reference.FilePath is null
            ? NamedKey(reference.Kind, reference.Name)
            : FileKey(reference.FilePath);
        return new AssetItem(key, reference.Kind, reference.Name, sourceName, reference.FilePath, previewPreset: reference.PreviewPreset);
    }
}
