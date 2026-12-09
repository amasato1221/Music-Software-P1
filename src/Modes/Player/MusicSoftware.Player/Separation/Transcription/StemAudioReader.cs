using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>分離した WAV を、採譜用にモノラル・指定のサンプリング周波数で読み込む。</summary>
public static class StemAudioReader
{
    /// <summary>
    /// 読み込む（左右は平均する）。
    /// </summary>
    /// <param name="path">WAV ファイル</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="cancel">中止</param>
    public static float[] ReadMono(string path, int sampleRate, CancellationToken cancel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var reader = new WaveFileReader(path);
        return ReadMono(reader.ToSampleProvider(), sampleRate, cancel);
    }

    /// <summary>
    /// 音を読み込む（左右は平均する）。
    /// </summary>
    public static float[] ReadMono(ISampleProvider source, int sampleRate, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ISampleProvider mono = source.WaveFormat.Channels switch
        {
            1 => source,
            2 => new StereoToMonoSampleProvider(source) { LeftVolume = 0.5f, RightVolume = 0.5f },
            _ => throw new InvalidDataException("モノラルかステレオの音声だけ読み込めます。"),
        };
        if (mono.WaveFormat.SampleRate != sampleRate)
        {
            mono = new WdlResamplingSampleProvider(mono, sampleRate);
        }

        var result = new List<float>();
        var buffer = new float[sampleRate];
        int read;
        while ((read = mono.Read(buffer.AsSpan())) > 0)
        {
            cancel.ThrowIfCancellationRequested();
            result.AddRange(buffer.AsSpan(0, read));
        }

        return result.ToArray();
    }
}
