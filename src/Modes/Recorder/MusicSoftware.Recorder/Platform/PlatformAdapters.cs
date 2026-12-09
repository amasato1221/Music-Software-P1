using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Platform;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Platform;

/// <summary>OS ごとの部品（<see cref="ModeContext"/> が持つもの）から録音・エフェクトの部品を作る。</summary>
public static class PlatformAdapters
{
    /// <summary>
    /// アプリが渡した OS ごとの部品（ごみ箱・音声ファイルの読み込み・MP3 変換・VST3）を使う構成を作る。
    /// それ以外（ファイル操作・時計・既定のフォルダ）は <see cref="RecorderPlatform.CreateDefault"/> と同じ。
    /// </summary>
    /// <param name="context">モードに渡される共通の部品</param>
    public static RecorderPlatform CreateRecorderPlatform(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        RecorderPlatform defaults = RecorderPlatform.CreateDefault();
        return new RecorderPlatform
        {
            FileSystem = defaults.FileSystem,
            RecycleBin = new DesktopShellRecycleBin(context.DesktopShell),
            FileOpener = new PlatformAudioFileOpener(context.AudioFiles),
            Mp3Encoder = new PlatformMp3Encoder(context.Mp3Encoder),
            Clock = defaults.Clock,
            DefaultRecordingFolder = defaults.DefaultRecordingFolder,
            PresetFolder = defaults.PresetFolder,
            Vst3Host = context.Vst3Host,
        };
    }
}

/// <summary>OS のごみ箱（<see cref="IDesktopShell"/>）へ移す。</summary>
public sealed class DesktopShellRecycleBin : IRecycleBin
{
    private readonly IDesktopShell _shell;

    /// <summary>作成する。</summary>
    public DesktopShellRecycleBin(IDesktopShell shell)
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
    }

    /// <inheritdoc />
    public void MoveToRecycleBin(string path) => _shell.MoveToTrash(path);
}

/// <summary>OS ごとの音声ファイルの読み込み（<see cref="IAudioFileReaders"/>）で開く。</summary>
public sealed class PlatformAudioFileOpener : IAudioFileOpener
{
    private readonly IAudioFileReaders _files;

    /// <summary>作成する。</summary>
    public PlatformAudioFileOpener(IAudioFileReaders files)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <inheritdoc />
    public string DialogFilter => _files.DialogFilter;

    /// <inheritdoc />
    public IAudioFile Open(string path)
    {
        WaveStream stream = _files.OpenForEditing(path);
        return new Handle(stream);
    }

    /// <inheritdoc />
    public TimeSpan? TryGetDuration(string path)
    {
        try
        {
            using WaveStream stream = _files.OpenForEditing(path);
            return stream.TotalTime;
        }
        catch (Exception)
        {
            // 長さは表示用なので、どんな理由で読めなくても「不明」にする
            return null;
        }
    }

    private sealed class Handle(WaveStream stream) : IAudioFile
    {
        private readonly ISampleProvider _samples = stream.AsSamples();

        public ISampleProvider Samples => _samples;

        public TimeSpan TotalTime => stream.TotalTime;

        public void Dispose() => stream.Dispose();
    }
}

/// <summary>OS ごとの MP3 変換（<see cref="IMp3FileEncoder"/>）を使う。</summary>
public sealed class PlatformMp3Encoder : IMp3Encoder
{
    private readonly IMp3FileEncoder _encoder;

    /// <summary>作成する。</summary>
    public PlatformMp3Encoder(IMp3FileEncoder encoder)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
    }

    /// <inheritdoc />
    public bool IsAvailable => _encoder.IsAvailable;

    /// <inheritdoc />
    public void Encode(string wavPath, string mp3Path, int bitrateKbps) => _encoder.Encode(wavPath, mp3Path, bitrateKbps);
}
