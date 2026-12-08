using System.Text.Json.Serialization;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Library;

/// <summary>
/// 素材ブラウザの保存データ（%APPDATA%\MusicSoftwareP1\browser\library.json）。素材のファイル自体には書き込まない。
/// </summary>
public sealed class AssetLibraryData
{
    /// <summary>形式の版</summary>
    public int Version { get; set; } = 1;

    /// <summary>利用者が追加したフォルダ</summary>
    public List<string> Folders { get; set; } = new();

    /// <summary>素材ごとの情報（キーは AssetItem.Key）</summary>
    public Dictionary<string, AssetMetadata> Items { get; set; } = new();
}

/// <summary>素材1つ分の利用者の情報と、長さの控え。</summary>
public sealed class AssetMetadata
{
    /// <summary>利用者が付けたタグ</summary>
    public List<string> Tags { get; set; } = new();

    /// <summary>お気に入り</summary>
    public bool Favorite { get; set; }

    /// <summary>利用者が決めた種類（自動判定を使うときは null）</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<AssetKind>))]
    public AssetKind? KindOverride { get; set; }

    /// <summary>長さの控え（秒）。ファイルの大きさと更新日時が同じ間は使い回す</summary>
    public double? DurationSeconds { get; set; }

    /// <summary>控えたときのファイルの大きさ</summary>
    public long? FileSize { get; set; }

    /// <summary>控えたときの更新日時（UTC の Ticks）</summary>
    public long? ModifiedTicks { get; set; }

    /// <summary>何も残す情報がないか（保存から外してよいか）</summary>
    [JsonIgnore]
    public bool IsEmpty => Tags.Count == 0 && !Favorite && KindOverride is null && DurationSeconds is null;
}
