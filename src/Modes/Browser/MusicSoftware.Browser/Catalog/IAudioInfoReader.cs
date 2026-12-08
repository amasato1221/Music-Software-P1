using NAudio.Wave;

namespace MusicSoftware.Browser.Catalog;

/// <summary>音声ファイルの長さを調べる。</summary>
public interface IAudioInfoReader
{
    /// <summary>長さを返す。読めなければ null（例外は出さない）。</summary>
    TimeSpan? GetDuration(string path);
}

/// <summary>
/// WAV だけを調べる（どの OS でも動く）。Windows では画面側がほかの形式も読める実装に差し替える。
/// </summary>
public sealed class WavInfoReader : IAudioInfoReader
{
    /// <inheritdoc />
    public TimeSpan? GetDuration(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            using var reader = new WaveFileReader(path);
            return reader.TotalTime;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
