using System.Runtime.InteropServices;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Browser.Catalog;
using NAudio.Wave;

namespace MusicSoftware.Browser.Preview;

/// <summary>OS ごとの音声ファイルの読み込み（<see cref="IAudioFileReaders"/>）で長さを調べ、試聴用に開く。</summary>
public sealed class PlatformAudioFiles : IAudioInfoReader, IAudioFileOpener
{
    private readonly IAudioFileReaders _files;

    /// <summary>作成する。</summary>
    public PlatformAudioFiles(IAudioFileReaders files)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <inheritdoc />
    public TimeSpan? GetDuration(string path)
    {
        try
        {
            using WaveStream stream = _files.OpenForEditing(path);
            return stream.TotalTime;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidDataException
            or ArgumentException or NotSupportedException or InvalidOperationException or COMException)
        {
            // 読めない・壊れたファイルは長さ不明として一覧に残す
            return null;
        }
    }

    /// <inheritdoc />
    public OpenedAudio Open(string path)
    {
        WaveStream stream = _files.OpenForEditing(path);
        return new OpenedAudio(stream.AsSamples(), stream);
    }
}
