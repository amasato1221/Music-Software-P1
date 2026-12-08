using System.ComponentModel;
using MusicSoftware.AudioEdit.Audio;

namespace MusicSoftware.AudioEdit.Pages;

/// <summary>
/// オーディオ編集画面の中の切替ページ（「タイミング」「音程」など）の約束事。
/// 共通部分（<see cref="ViewModels.AudioEditViewModel"/>）が読込・波形・試聴・保存を受け持ち、
/// 各ページは「今の音にどんな編集をかけるか」だけを受け持つ。
/// </summary>
/// <remarks>
/// 流れ：ファイルを開く／確定する → <see cref="Load"/> に今の音が渡る → ページで編集 →
/// 試聴・確定・保存のときに <see cref="CreateRenderer"/> で編集内容の写しを取り、計算用のスレッドで音を作る。
/// </remarks>
public interface IAudioEditPage : INotifyPropertyChanged
{
    /// <summary>切替ボタンに出す名前</summary>
    string Title { get; }

    /// <summary>まだ確定していない編集があるか（変わったら PropertyChanged で通知する）</summary>
    bool HasPendingEdits { get; }

    /// <summary>編集する音が変わった（開いた・確定した・最初に戻した）。null は音を閉じたとき。ページの編集は捨てる。</summary>
    void Load(AudioClip? clip);

    /// <summary>
    /// 今の編集内容の写しを取り、音を作る処理を返す（UI スレッドで呼ぶ）。
    /// 返した処理は計算用のスレッドで呼ばれるため、ページの状態に触れてはいけない。
    /// </summary>
    Func<AudioClip, AudioClip> CreateRenderer();
}
