using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Platform;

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
}
