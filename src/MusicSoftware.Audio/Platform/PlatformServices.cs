using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Settings;

namespace MusicSoftware.Audio.Platform;

/// <summary>音声出力デバイス（共通ミキサーを鳴らす）。アプリが作って開き、終了時に Dispose する。</summary>
public interface IAudioOutputDevice : IAudioOutput, IDisposable
{
    /// <summary>出力デバイスの一覧</summary>
    IReadOnlyList<AudioDeviceInfo> GetDevices();

    /// <summary>デバイスを開いて鳴らし始める（開き直しにも使う）。失敗した場合は既定のデバイスで再試行する。</summary>
    /// <param name="deviceId">デバイスID（null は既定のデバイス）</param>
    /// <param name="bufferMs">バッファ（ミリ秒）</param>
    void Start(string? deviceId, int bufferMs);

    /// <summary>この実装で低遅延（排他モード）を選べるか</summary>
    bool SupportsExclusiveMode => false;

    /// <summary>
    /// 方式を指定してデバイスを開く。排他モードで開けなかった場合は共有モードで開く
    /// （開けたかどうかは <see cref="IAudioOutput.IsExclusive"/> で分かる）。
    /// 排他モードがない実装は方式を無視して <see cref="Start(string?, int)"/> と同じ動きをする。
    /// </summary>
    /// <param name="deviceId">デバイスID（null は既定のデバイス）</param>
    /// <param name="bufferMs">バッファ（ミリ秒）</param>
    /// <param name="mode">出力の方式</param>
    void Start(string? deviceId, int bufferMs, AudioOutputMode mode) => Start(deviceId, bufferMs);

    /// <summary>
    /// 方式と ASIO ドライバーを指定してデバイスを開く。ASIO で開けなかった場合は共有モードで開く
    /// （開けた方式は <see cref="IAudioOutput.ActiveMode"/> で分かる）。ASIO がない実装は 3 引数の Start と同じ動きをする。
    /// </summary>
    /// <param name="deviceId">デバイスID（null は既定のデバイス。ASIO のときは使わない）</param>
    /// <param name="bufferMs">バッファ（ミリ秒。ASIO のときはドライバーの設定に従う）</param>
    /// <param name="mode">出力の方式</param>
    /// <param name="asioDriverName">ASIO ドライバーの名前（null は最初のドライバー）</param>
    void Start(string? deviceId, int bufferMs, AudioOutputMode mode, string? asioDriverName) => Start(deviceId, bufferMs, mode);

    /// <summary>入っている ASIO ドライバーの名前（ASIO がない実装・OS では空）</summary>
    IReadOnlyList<string> GetAsioDrivers() => Array.Empty<string>();

    /// <summary>ASIO ドライバーの設定画面（メーカーのもの）を開く。ASIO がない実装では何もしない。</summary>
    /// <param name="driverName">ドライバーの名前</param>
    void ShowAsioControlPanel(string driverName)
    {
    }
}

/// <summary>録音デバイス。アプリが終了時に Dispose する。</summary>
public interface IAudioInputDevice : IAudioInput, IDisposable
{
}

/// <summary>MIDI 入力デバイス。アプリが終了時に Dispose する。</summary>
public interface IMidiInputDevice : IMidiInput, IDisposable
{
}

/// <summary>
/// OS ごとに違う部品のまとめ。Windows 用（MusicSoftware.Platform.Windows）と
/// Mac 用（MusicSoftware.Platform.Mac）がそれぞれ作り、アプリが起動時に OS に合わせて選ぶ。
/// </summary>
public sealed class PlatformServices
{
    /// <summary>音声出力</summary>
    public required IAudioOutputDevice AudioOutput { get; init; }

    /// <summary>録音</summary>
    public required IAudioInputDevice AudioInput { get; init; }

    /// <summary>MIDI 入力</summary>
    public required IMidiInputDevice MidiInput { get; init; }

    /// <summary>音声ファイルの読み込み</summary>
    public required IAudioFileReaders AudioFiles { get; init; }

    /// <summary>MP3 の書き出し</summary>
    public required IMp3FileEncoder Mp3Encoder { get; init; }

    /// <summary>ファイルを見せる・ごみ箱へ移す</summary>
    public required IDesktopShell DesktopShell { get; init; }

    /// <summary>スマホから受け取った m4a などを WAV に変える</summary>
    public required IAudioFileConverter WavConverter { get; init; }

    /// <summary>OS のメディア操作（メディアキー・再生中の表示）。指定しなければ使えない扱い</summary>
    public IMediaSession MediaSession { get; init; } = UnsupportedMediaSession.Instance;

    /// <summary>アプリのアイコン（Mac の Dock）の進み具合と知らせ（Issue #181）。指定しなければ出さない</summary>
    public MusicSoftware.Core.Services.IAppIconProgress AppIcon { get; init; } = MusicSoftware.Core.Services.UnsupportedAppIconProgress.Instance;
}
