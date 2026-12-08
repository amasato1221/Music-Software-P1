using System.IO;
using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Preview;
using NAudio.Wave;

namespace MusicSoftware.Browser.Views.Platform;

/// <summary>
/// NAudio の AudioFileReader（WAV / MP3 / AIFF、その他は Media Foundation）で長さを調べる・試聴用に開く（Windows 用）。
/// </summary>
internal sealed class MediaFoundationAudio : IAudioInfoReader, IAudioFileOpener
{
    /// <inheritdoc />
    public TimeSpan? GetDuration(string path)
    {
        try
        {
            using var reader = new AudioFileReader(path);
            return reader.TotalTime;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidDataException
            or ArgumentException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public OpenedAudio Open(string path)
    {
        var reader = new AudioFileReader(path);
        return new OpenedAudio(reader, reader);
    }
}
