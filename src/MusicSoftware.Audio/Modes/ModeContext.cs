using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;

namespace MusicSoftware.Audio.Modes;

/// <summary>
/// モードに渡す共通サービスのまとめ。App が起動時に1つ作り、全モードに配る。
/// </summary>
public sealed class ModeContext
{
    /// <summary>UIスレッドへの処理の受け渡し</summary>
    public required IUiDispatcher Dispatcher { get; init; }

    /// <summary>ダイアログ</summary>
    public required IDialogService Dialogs { get; init; }

    /// <summary>設定</summary>
    public required ISettingsStore Settings { get; init; }

    /// <summary>ログ</summary>
    public required IAppLogger Logger { get; init; }

    /// <summary>ステータスバー</summary>
    public required IStatusReporter Status { get; init; }

    /// <summary>時間のかかる処理の進み具合（ステータスバー・タスクバーに出す。指定しなければ出さない、Issue #181）</summary>
    public IBackgroundTasks Tasks { get; init; } = NullBackgroundTasks.Instance;

    /// <summary>モードの切替</summary>
    public required IModeNavigator Navigator { get; init; }

    /// <summary>共通ミキサー（音の出力）</summary>
    public required IAudioOutput AudioOutput { get; init; }

    /// <summary>録音デバイスからの入力</summary>
    public required IAudioInput AudioInput { get; init; }

    /// <summary>MIDI キーボードの入力</summary>
    public required IMidiInput MidiInput { get; init; }

    /// <summary>楽器の作成（シンセ完成前は簡易なサイン波音源）</summary>
    public required ISynthesizerFactory SynthesizerFactory { get; init; }

    /// <summary>プレイヤーのプレイリストへの追加</summary>
    public required IPlaylistSink PlaylistSink { get; init; }

    /// <summary>VST3 プラグインのホスト（指定しなければ使えない扱い。Windows では App が1つ作って全モードに配る）</summary>
    public IVst3Host Vst3Host { get; init; } = UnsupportedVst3Host.Instance;

    /// <summary>失敗の報告（不具合の送信。指定しなければ何も送らない）</summary>
    public IProblemReporter ProblemReporter { get; init; } = NullProblemReporter.Instance;

    /// <summary>シーケンサーへのトラックの追加（指定しなければ受け取り先なし）</summary>
    public ITrackImportSink TrackImportSink { get; init; } = new TrackImportSinkProxy();

    /// <summary>サンプラーのパッドへの音声ファイルの送り先（App がサンプラーにつなぐ。つながなければ送れない）</summary>
    public SamplerImportProxy SamplerImport { get; init; } = new();

    /// <summary>シーケンサーの曲のテンポ・拍子の読み先（App がシーケンサーにつなぐ。つながなければ読めない）</summary>
    public SongTempoProxy SongTempo { get; init; } = new();

    /// <summary>音声ファイルをほかのモードへ送る「送る ▾」の窓口（App の ModeCatalog が送り先の一覧につなぐ。つながなければ送り先なし）</summary>
    public AudioSendService AudioSend { get; init; } = new();

    /// <summary>音声ファイルの読み込み（OS ごとの実装。既定は WAV・AIFF のみ）</summary>
    public IAudioFileReaders AudioFiles { get; init; } = BasicAudioFileReaders.Instance;

    /// <summary>MP3 の書き出し（OS ごとの実装。既定は使えない）</summary>
    public IMp3FileEncoder Mp3Encoder { get; init; } = UnsupportedMp3FileEncoder.Instance;

    /// <summary>ファイルを見せる・ごみ箱へ移す（OS ごとの実装。既定は使えない）</summary>
    public IDesktopShell DesktopShell { get; init; } = UnsupportedDesktopShell.Instance;

    /// <summary>OS のメディア操作（メディアキー・音量の表示・タスクバーのボタン・「再生中」）。プレイヤーが使う。指定しなければ使えない扱い</summary>
    public IMediaSession MediaSession { get; init; } = UnsupportedMediaSession.Instance;

    /// <summary>保存先の空き容量の調べ方（録音・書き出しなどの前の確認に使う。既定は本物のドライブ）</summary>
    public IFreeSpaceProbe FreeSpace { get; init; } = DriveFreeSpaceProbe.Instance;
}
