using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Audio.Modes;

/// <summary>
/// 再生・試聴を始める前に、出力先（スピーカーなど）を開いているかを確かめる。
/// 開いていなければメッセージを出す（再生しても音が出ないため、呼び出し側は再生を始めない）。
/// </summary>
public static class OutputDeviceCheck
{
    /// <summary>メッセージの題名</summary>
    public const string Title = "出力先のスピーカー";

    /// <summary>出力先を開いていないときのメッセージ</summary>
    public const string Message =
        "出力先のスピーカーが選ばれていないため、再生できません。\n" +
        "画面下のステータスバーの「出力: …」を押して、使うスピーカーを選んでください。";

    /// <summary>
    /// 出力先を開いているか確かめる。開いていなければメッセージを出して false を返す。
    /// </summary>
    /// <param name="output">共通ミキサー</param>
    /// <param name="dialogs">ダイアログ</param>
    /// <returns>鳴らせる状態なら true</returns>
    public static bool EnsureReady(IAudioOutput output, IDialogService dialogs)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(dialogs);
        if (output.IsDeviceOpen)
        {
            return true;
        }

        dialogs.ShowError(Title, Message);
        return false;
    }

    /// <summary>モードの共通サービスを使って確かめる。</summary>
    /// <param name="context">モードの共通サービス</param>
    /// <returns>鳴らせる状態なら true</returns>
    public static bool EnsureReady(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return EnsureReady(context.AudioOutput, context.Dialogs);
    }
}
