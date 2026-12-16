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
    public static PlatformServices Create(IAppLogger logger)
    {
        // ASIO は入力と出力を同じ装置で扱うので、出力と録音で 1 つを共有する
        var asio = new AsioEngine(logger);
        return Create(logger, asio);
    }

    private static PlatformServices Create(IAppLogger logger, AsioEngine asio) => new()
    {
        AudioOutput = new WasapiAudioOutput(logger, asio),
        AudioInput = new WasapiAudioInput(logger, asio),
        MidiInput = new NAudioMidiInput(logger),
        AudioFiles = new WindowsAudioFileReaders(),
        Mp3Encoder = new MediaFoundationMp3FileEncoder(),
        DesktopShell = new WindowsDesktopShell(),
        WavConverter = new MediaFoundationConverter(),
    };
}
