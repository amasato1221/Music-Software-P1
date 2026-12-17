namespace MusicSoftware.Core.Help;

/// <summary>一覧が空のときに出す案内（文と、押すと最初の操作をするボタンの名前）。</summary>
/// <param name="Message">1〜2行の説明</param>
/// <param name="ActionLabel">ボタンの名前（ボタンを出さないときは null）</param>
public sealed record EmptyListHint(string Message, string? ActionLabel = null);

/// <summary>
/// 一覧が空のときに、次に何をすればよいかを案内する文と、出すかどうかの判定（Issue #190、docs/02_詳細設計書.md 2.33）。
/// 画面の部品（WPF 版・Mac 版の EmptyListHintView）は文を出すだけにして、どの文を出すかはここで決める。
/// </summary>
public static class EmptyListHints
{
    /// <summary>録音一覧が空のとき</summary>
    public static EmptyListHint Recordings { get; } = new("⏺ 録音 を押すと、録った音がここに入ります。");

    /// <summary>素材ブラウザで素材を探している最中（一覧はまだ空）</summary>
    public static EmptyListHint AssetsScanning { get; } = new("素材を探しています…");

    /// <summary>素材ブラウザで素材が1つも見つからないとき</summary>
    public static EmptyListHint AssetsNone { get; } = new("素材が見つかりません。素材のフォルダを追加すると、ここに一覧が出ます。", "フォルダを追加…");

    /// <summary>素材ブラウザで、絞り込みのせいで1つも出ないとき</summary>
    public static EmptyListHint AssetsFilteredOut { get; } = new("条件に合う素材がありません。", "絞り込みを外す");

    /// <summary>サンプラーの保存したキットが空のとき（キットの欄の中に出すので短く）</summary>
    public static EmptyListHint Kits { get; } = new("（まだありません）");

    /// <summary>サンプラーの保存したキットが空のときのくわしい説明（ツールチップ）</summary>
    public const string KitsDetail = "パッドに音を入れて「保存」すると、ここから選んで開けます。";

    /// <summary>ミキサーのエフェクト欄が空のとき（細い欄に出すので短く）</summary>
    public static EmptyListHint Inserts { get; } = new("なし（下の ＋ で追加）");

    /// <summary>新しい曲でノートが1つもないときのピアノロールの案内</summary>
    public static EmptyListHint PianoRoll { get; } = new("鉛筆でクリックすると音を置けます。MIDI キーボードの録音や「入力補助」でも入れられます。", "サンプル曲を開く");

    /// <summary>
    /// 件数と案内から、案内を出すかを決める（件数が 0 で、案内の文があるときだけ出す）。
    /// </summary>
    /// <param name="count">一覧の件数</param>
    /// <param name="message">案内の文（null や空なら出さない）</param>
    public static bool ShouldShow(int count, string? message) => count == 0 && !string.IsNullOrEmpty(message);

    /// <summary>
    /// 画面の部品に渡された一覧の件数を数える（一覧がないときは 0。ICollection はその件数、ほかは数える）。
    /// </summary>
    /// <param name="items">一覧（null 可）</param>
    public static int CountOf(System.Collections.IEnumerable? items)
    {
        if (items is null)
        {
            return 0;
        }

        if (items is System.Collections.ICollection collection)
        {
            return collection.Count;
        }

        int count = 0;
        foreach (object? _ in items)
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// 素材ブラウザの一覧が空のときの案内を決める（表示中が 1 件以上なら null）。
    /// 探している最中 → 探している、素材が 0 件 → フォルダの追加、絞り込み中 → 絞り込みを外す の順に決める。
    /// </summary>
    /// <param name="totalCount">見つかった素材の数（絞り込む前）</param>
    /// <param name="shownCount">絞り込んで一覧に出ている数</param>
    /// <param name="isFiltered">絞り込みの条件があるか（<see cref="IsAssetFilterActive"/>）</param>
    /// <param name="isScanning">素材を探している最中か</param>
    public static EmptyListHint? ForAssets(int totalCount, int shownCount, bool isFiltered, bool isScanning)
    {
        if (shownCount > 0)
        {
            return null;
        }

        if (isScanning)
        {
            return AssetsScanning;
        }

        if (totalCount == 0)
        {
            return AssetsNone;
        }

        return isFiltered ? AssetsFilteredOut : null;
    }

    /// <summary>
    /// 素材ブラウザに絞り込みの条件があるか（検索語・種類・タグ・お気に入りのどれか1つでもあれば true）。
    /// </summary>
    /// <param name="searchText">検索語（空白だけなら条件なし）</param>
    /// <param name="hasKind">種類を選んでいるか（「すべて」以外）</param>
    /// <param name="tagCount">選んでいるタグの数</param>
    /// <param name="favoritesOnly">お気に入りだけ表示か</param>
    public static bool IsAssetFilterActive(string? searchText, bool hasKind, int tagCount, bool favoritesOnly) =>
        !string.IsNullOrWhiteSpace(searchText) || hasKind || tagCount > 0 || favoritesOnly;

    /// <summary>
    /// ピアノロールに案内を出すか。ノートを置けるトラック（MIDI）を選んでいて、曲のどこにもノートも音声クリップもないときだけ出す。
    /// </summary>
    /// <param name="isNoteTrackSelected">MIDI トラックを選んでいるか（音声トラック・未選択なら false）</param>
    /// <param name="songHasNotes">曲のどれかのトラックにノートがあるか</param>
    /// <param name="songHasClips">曲のどれかの音声トラックにクリップがあるか</param>
    public static bool ShouldShowPianoRollHint(bool isNoteTrackSelected, bool songHasNotes, bool songHasClips) =>
        isNoteTrackSelected && !songHasNotes && !songHasClips;
}
