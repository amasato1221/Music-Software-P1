using MusicSoftware.Core.Editing;

namespace MusicSoftware.AudioEdit.Pages;

/// <summary>
/// 編集を1手ずつ元に戻せるページ（Issue #171）。
/// 共通部分（<see cref="ViewModels.AudioEditViewModel"/>）が履歴を渡し、ページは自分の操作をその履歴に積む。
/// 「編集を確定」「最初に戻す」を元に戻すときは、確定の前に取った写し（<see cref="CaptureSnapshot"/>）に戻す。
/// </summary>
public interface IUndoableEditPage : IAudioEditPage
{
    /// <summary>操作を積む履歴（null なら積まない）</summary>
    UndoHistory? History { get; set; }

    /// <summary>今の状態（音・解析結果・編集）の写しを取る。</summary>
    object CaptureSnapshot();

    /// <summary>
    /// 写しの状態に戻す（解析結果も写しのものを使うので、解析し直さない。写しが解析の途中だったときだけ解析し直す）。
    /// 自分の写しでないものを渡したときは何もしない。
    /// </summary>
    void RestoreSnapshot(object snapshot);
}
