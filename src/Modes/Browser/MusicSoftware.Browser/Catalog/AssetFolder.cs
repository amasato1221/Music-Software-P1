using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Catalog;

/// <summary>
/// 音声ファイルを探すフォルダ1つ分。
/// </summary>
/// <param name="Name">一覧に出す場所の名前</param>
/// <param name="Path">フォルダの場所</param>
/// <param name="IsBuiltIn">アプリが決めた場所か（一覧から外せない）</param>
/// <param name="FixedKind">この場所のファイルの種類が決まっているとき（内蔵ドラムはワンショット）</param>
/// <param name="AutoTag">この場所のファイルに自動で付けるタグ（なければ null）</param>
public sealed record AssetFolder(string Name, string Path, bool IsBuiltIn, AssetKind? FixedKind = null, string? AutoTag = null);
