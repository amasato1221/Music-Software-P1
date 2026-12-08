using NAudio.Wave;

namespace MusicSoftware.AudioEdit.Audio;

/// <summary>音声ファイルを読み込んで <see cref="AudioClip"/> にする。</summary>
public interface IAudioClipDecoder
{
    /// <summary>ファイル選択ダイアログのフィルター</summary>
    string DialogFilter { get; }

    /// <summary>読み込む。読めない場合は例外を投げる。</summary>
    AudioClip Decode(string path);
}

/// <summary>WAV だけを読む（どの OS でも動く）。画面側は MP3 なども読めるものに差し替える。</summary>
public sealed class WavAudioClipDecoder : IAudioClipDecoder
{
    /// <inheritdoc />
    public string DialogFilter => "WAV ファイル|*.wav|すべてのファイル|*.*";

    /// <inheritdoc />
    public AudioClip Decode(string path)
    {
        using var reader = new WaveFileReader(path);
        return AudioClipIo.ReadAll(reader.ToSampleProvider());
    }
}

/// <summary>音のデータの読み書き。</summary>
public static class AudioClipIo
{
    /// <summary>保存ダイアログのフィルター</summary>
    public const string SaveFilter = "WAV ファイル|*.wav";

    /// <summary>
    /// 音を最後まで（上限＋1秒まで）読み、48kHz・ステレオにする。上限を超えた分は切る。
    /// </summary>
    public static AudioClip ReadAll(ISampleProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        WaveFormat format = provider.WaveFormat;
        int channels = Math.Max(1, format.Channels);

        // 上限より1秒長く読めば、上限を超えたかどうか分かる
        long limit = (long)(AudioClip.MaxSeconds + 1) * format.SampleRate * channels;
        var samples = new List<float>();
        var chunk = new float[format.SampleRate * channels / 10 + channels];
        while (samples.Count < limit)
        {
            int read = provider.Read(chunk);
            if (read <= 0)
            {
                break;
            }

            samples.AddRange(chunk.AsSpan(0, (int)Math.Min(read, limit - samples.Count)));
        }

        return AudioClip.FromInterleaved(samples.ToArray(), channels, format.SampleRate);
    }

    /// <summary>WAV（24bit 整数、48kHz、ステレオ）として書き出す。範囲外の値は ±1 に収める。</summary>
    public static void WriteWav(AudioClip clip, string path)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentException.ThrowIfNullOrEmpty(path);
        var format = new WaveFormat(AudioClip.SampleRate, 24, AudioClip.Channels);

        // NAudio の WaveFileWriter(Stream) は Dispose してもストリームを閉じないため、ストリームも自分で閉じる
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using (var writer = new WaveFileWriter(stream, format))
        {
            ReadOnlySpan<float> data = clip.AsSpan();
            var block = new float[4096];
            for (int offset = 0; offset < data.Length; offset += block.Length)
            {
                int count = Math.Min(block.Length, data.Length - offset);
                for (int i = 0; i < count; i++)
                {
                    block[i] = Math.Clamp(data[offset + i], -1f, 1f);
                }

                writer.WriteSamples(block, 0, count);
            }
        }
    }
}
