namespace MusicSoftware.Core.Services;

/// <summary>ファイル選択や確認メッセージなど、ダイアログの表示。</summary>
public interface IDialogService
{
    /// <summary>開くファイルを選ぶ。キャンセル時は空の一覧。</summary>
    /// <param name="title">ダイアログのタイトル</param>
    /// <param name="filter">フィルター（例 "音声ファイル|*.mp3;*.wav|すべて|*.*"）</param>
    /// <param name="multiselect">複数選択を許すか</param>
    IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect);

    /// <summary>保存先のファイルを選ぶ。キャンセル時は null。</summary>
    string? SaveFile(string title, string filter, string defaultFileName);

    /// <summary>フォルダを選ぶ。キャンセル時は null。</summary>
    string? PickFolder(string title);

    /// <summary>はい／いいえの確認。はいなら true。</summary>
    bool Confirm(string title, string message);

    /// <summary>エラーメッセージを表示する。</summary>
    void ShowError(string title, string message);

    /// <summary>
    /// 保存していない変更の確認（「保存する」「保存しない」「キャンセル」の3択。既定のボタンは「保存する」、Esc・×はキャンセル）。
    /// 既定の実装は、3択を出せない実装（テスト用の偽物など）のために <see cref="Confirm"/> の「はい」を「保存しない」、
    /// 「いいえ」を「キャンセル」とみなす（以前の「破棄しますか？」と同じ動き）。
    /// </summary>
    /// <param name="title">ダイアログのタイトル</param>
    /// <param name="message">メッセージ（例「「無題」への変更を保存しますか？」）</param>
    SaveChoice AskSave(string title, string message) =>
        Confirm(title, message) ? SaveChoice.DontSave : SaveChoice.Cancel;

    /// <summary>
    /// 保存していない変更が複数あるときの確認。一覧のチェックで保存するものを選ぶ（初めはすべてチェック済み）。
    /// 「保存して閉じる」なら選んだものの番号（<paramref name="items"/> の並び、0 から）、
    /// 「保存せずに閉じる」なら空、「キャンセル」・Esc・×なら null を返す。
    /// 既定の実装は <see cref="Confirm"/> の「はい」を「保存せずに閉じる」、「いいえ」を「キャンセル」とみなす。
    /// </summary>
    /// <param name="title">ダイアログのタイトル</param>
    /// <param name="message">一覧の上に出す説明</param>
    /// <param name="items">保存していないものの名前（例「シーケンサー：無題」）</param>
    IReadOnlyList<int>? AskSaveMany(string title, string message, IReadOnlyList<string> items) =>
        Confirm(title, message) ? Array.Empty<int>() : null;
}
