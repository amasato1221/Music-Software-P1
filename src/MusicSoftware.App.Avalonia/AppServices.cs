using MusicSoftware.App.PhoneImport;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Feedback;
using MusicSoftware.Core.Logging;

namespace MusicSoftware.App.Avalonia;

/// <summary>メイン画面が設定画面などで使うデバイス類（WPF 版の AppServices と同じ）。</summary>
/// <param name="AudioOutput">出力</param>
/// <param name="AudioInput">入力</param>
/// <param name="MidiInput">MIDI 入力</param>
/// <param name="Logger">ログ</param>
/// <param name="PhoneImport">スマホからの取り込み</param>
internal sealed record AppServices(
    IAudioOutputDevice AudioOutput,
    IAudioInputDevice AudioInput,
    IMidiInputDevice MidiInput,
    IAppLogger Logger,
    PhoneImportComponents PhoneImport)
{
    /// <summary>意見の送り先（null なら「意見・要望を送る」を出さない）</summary>
    public IFeedbackSender? Feedback { get; init; }

    /// <summary>終了時に保存していない変更をまとめて確認するダイアログ（null なら各モードが順に確認する。画面プレビューのテストなど）</summary>
    public MusicSoftware.Core.Services.IDialogService? Dialogs { get; init; }

    /// <summary>今日のログを読む（意見に添える。読めなければ null）</summary>
    public Func<string?> ReadLog { get; init; } = () => null;

    /// <summary>フォルダを開いて見せる（「データと容量」の画面で使う）</summary>
    public MusicSoftware.Core.Platform.IDesktopShell DesktopShell { get; init; } = MusicSoftware.Core.Platform.UnsupportedDesktopShell.Instance;

    /// <summary>アプリのアイコン（Dock）に進み具合を出し、終わったら跳ねさせる（Issue #181）</summary>
    public MusicSoftware.Core.Services.IAppIconProgress AppIcon { get; init; } = MusicSoftware.Core.Services.UnsupportedAppIconProgress.Instance;

    /// <summary>この起動で送った意見の数</summary>
    public FeedbackSession FeedbackSession { get; } = new();
}
