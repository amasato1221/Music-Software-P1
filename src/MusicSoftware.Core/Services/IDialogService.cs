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
}
