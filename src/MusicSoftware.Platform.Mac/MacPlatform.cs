using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Mac.Audio;
using MusicSoftware.Platform.Mac.Files;
using MusicSoftware.Platform.Mac.Midi;
using MusicSoftware.Platform.Mac.Shell;

namespace MusicSoftware.Platform.Mac;

/// <summary>Mac 用の OS ごとの部品を作る。</summary>
public static class MacPlatform
{
    /// <summary>作成する（デバイスはまだ開かない）。MP3 の書き出しは Mac では使えない。</summary>
    /// <param name="logger">ログ</param>
    /// <param name="tempFolder">MP3・M4A などを読むときの一時的な WAV を置くフォルダ</param>
    public static PlatformServices Create(IAppLogger logger, string tempFolder)
    {
        var afconvert = new Afconvert(ProcessCommandRunner.Instance);
        return new PlatformServices
        {
            AudioOutput = new PortAudioOutput(logger),
            AudioInput = new PortAudioInput(logger),
            // 複数の MIDI 機器を同時に使い、抜き差しを見張れるよう、1台用の部品を機器ごとに作って束ねる
            MidiInput = new MusicSoftware.Audio.Midi.MidiInputHub(() => new CoreMidiInput(logger), logger),
            AudioFiles = new MacAudioFileReaders(afconvert, tempFolder),
            Mp3Encoder = UnsupportedMp3FileEncoder.Instance,
            DesktopShell = new MacDesktopShell(ProcessCommandRunner.Instance),
            WavConverter = new AfconvertWavConverter(afconvert),
            MediaSession = (IMediaSession?)MacMediaSession.TryCreate(logger) ?? UnsupportedMediaSession.Instance,
            AppIcon = new MacDockProgress(logger),
        };
    }
}
