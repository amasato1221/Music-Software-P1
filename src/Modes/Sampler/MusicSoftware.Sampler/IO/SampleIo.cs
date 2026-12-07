using MusicSoftware.Sampler.Engine;
using NAudio.Wave;

namespace MusicSoftware.Sampler.IO;

/// <summary>音声ファイルを読み込んで <see cref="SampleBuffer"/> にする。</summary>
public interface ISampleFileDecoder
{
    /// <summary>ファイル選択ダイアログのフィルター</summary>
    string DialogFilter { get; }

    /// <summary>読み込む。読めない場合は例外を投げる。</summary>
    SampleBuffer Decode(string path);
}

/// <summary>WAV だけを読む（どの OS でも動く）。画面側は MP3 なども読めるものに差し替える。</summary>
public sealed class WavSampleDecoder : ISampleFileDecoder
{
    /// <inheritdoc />
    public string DialogFilter => "WAV ファイル|*.wav|すべてのファイル|*.*";

    /// <inheritdoc />
    public SampleBuffer Decode(string path)
    {
        using var reader = new WaveFileReader(path);
        return SampleIo.ReadAll(reader.ToSampleProvider());
    }
}

/// <summary>音のデータの読み書き。</summary>
public static class SampleIo
{
    /// <summary>
    /// 音を最後まで（上限＋1秒まで）読み、48kHz・ステレオにする。上限を超えた分は切る。
    /// </summary>
    public static SampleBuffer ReadAll(ISampleProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        WaveFormat format = provider.WaveFormat;
        int channels = Math.Max(1, format.Channels);

        // 上限より1秒長く読めば、上限を超えたかどうか分かる
        long limit = (long)(SampleBuffer.MaxSeconds + 1) * format.SampleRate * channels;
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

        return SampleBuffer.FromInterleaved(samples.ToArray(), channels, format.SampleRate);
    }

    /// <summary>WAV（32bit float、48kHz、ステレオ）として書き出す。</summary>
    public static void WriteWav(SampleBuffer buffer, string path)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        var format = WaveFormat.CreateIeeeFloatWaveFormat(SampleBuffer.SampleRate, SampleBuffer.Channels);

        // NAudio の WaveFileWriter(Stream) は Dispose してもストリームを閉じないため、ストリームも自分で閉じる
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using (var writer = new WaveFileWriter(stream, format))
        {
            writer.WriteSamples(buffer.AsSpan().ToArray(), 0, buffer.AsSpan().Length);
        }
    }
}
