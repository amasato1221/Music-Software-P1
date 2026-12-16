namespace MusicSoftware.Core.Assets;

/// <summary>
/// 素材ブラウザからモードへ読み込む素材。
/// </summary>
/// <param name="Kind">種類</param>
/// <param name="Name">名前（プリセット名・キット名・ファイル名）</param>
/// <param name="FilePath">音声ファイルの場所（音声のときだけ。プリセット・キットは null）</param>
/// <param name="PreviewPreset">試聴に使う楽器の音色名（ISynthesizerFactory.Create に渡す名前。試聴できないものは null）</param>
/// <param name="OpenHint">読み込み先のモードへの頼み（例：オーディオ編集の「切り貼り」ページで開く。分からない頼みは無視してよい。なければ null）</param>
/// <param name="Bpm">素材のテンポ（BPM。ファイル名などから分かったときだけ。シーケンサーは曲のテンポに合わせるのに使う（Issue #166）。分からなければ null）</param>
public sealed record AssetReference(AssetKind Kind, string Name, string? FilePath, string? PreviewPreset = null, string? OpenHint = null, double? Bpm = null);

/// <summary>
/// 素材ブラウザへ自分の素材（プリセット・キットなど）を知らせるモード。
/// モード（IModeModule）がこのインターフェースも実装すると、ModeCatalog が素材ブラウザに登録する。
/// </summary>
public interface IAssetProvider
{
    /// <summary>一覧に出す場所の名前（例：「シンセ」）</summary>
    string AssetSourceName { get; }

    /// <summary>今ある素材の一覧。UI スレッドから呼ばれる。</summary>
    IReadOnlyList<AssetReference> ListAssets();
}

/// <summary>
/// 素材ブラウザから素材を受け取るモード。モード（IModeModule）がこのインターフェースも実装すると、
/// ModeCatalog が素材ブラウザの読み込み先として登録する。
/// </summary>
public interface IAssetLoadTarget
{
    /// <summary>読み込んだあとに切り替えるモードID</summary>
    string ModeId { get; }

    /// <summary>
    /// 読み込みボタンに出す名前（例：「サンプラーのパッドへ」）。この種類を受け取れないときは null。
    /// </summary>
    string? GetLoadLabel(AssetKind kind);

    /// <summary>
    /// 素材を読み込む。UI スレッドから呼ばれる。失敗したときはモード側でメッセージを出して false を返す。
    /// </summary>
    bool LoadAsset(AssetReference asset);
}
