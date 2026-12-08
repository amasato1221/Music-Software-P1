using NAudio.Wave;

namespace MusicSoftware.Browser.Preview;

/// <summary>開いた音声ファイル（Provider で読み、使い終わったら Owner を Dispose する）。</summary>
/// <param name="Provider">音</param>
/// <param name="Owner">片付けるもの</param>
public sealed record OpenedAudio(ISampleProvider Provider, IDisposable Owner);

/// <summary>試聴用に音声ファイルを開く。</summary>
public interface IAudioFileOpener
{
    /// <summary>開く。開けなければ例外を出す。</summary>
    OpenedAudio Open(string path);
}

/// <summary>WAV だけを開く（どの OS でも動く）。Windows では画面側が MP3 なども開ける実装に差し替える。</summary>
public sealed class WavFileOpener : IAudioFileOpener
{
    /// <inheritdoc />
    public OpenedAudio Open(string path)
    {
        var reader = new WaveFileReader(path);
        try
        {
            return new OpenedAudio(reader.ToSampleProvider(), reader);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }
}
