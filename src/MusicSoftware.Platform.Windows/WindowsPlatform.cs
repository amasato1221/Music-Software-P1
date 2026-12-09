using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Windows.Audio;
using MusicSoftware.Platform.Windows.Files;
using MusicSoftware.Platform.Windows.Midi;
using MusicSoftware.Platform.Windows.Shell;

namespace MusicSoftware.Platform.Windows;

/// <summary>Windows 用の OS ごとの部品を作る。</summary>
public static class WindowsPlatform
{
    /// <summary>作成する（デバイスはまだ開かない）。</summary>
    /// <param name="logger">ログ</param>
    public static PlatformServices Create(IAppLogger logger) => new()
    {
        AudioOutput = new WasapiAudioOutput(logger),
        AudioInput = new WasapiAudioInput(logger),
        MidiInput = new NAudioMidiInput(logger),
        AudioFiles = new WindowsAudioFileReaders(),
        Mp3Encoder = new MediaFoundationMp3FileEncoder(),
        DesktopShell = new WindowsDesktopShell(),
        WavConverter = new MediaFoundationConverter(),
    };
}
