using MusicSoftware.Recorder.Recording;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Comping;

/// <summary>読み込んだ音（インターリーブ）。</summary>
public sealed record LoadedAudio(float[] Samples, int SampleRate, int Channels)
{
    /// <summary>フレーム数</summary>
    public long Frames => Samples.Length / Channels;
}

/// <summary>音をメモリに読み込む。</summary>
public static class AudioLoader
{
    /// <summary>
    /// 最大 maxFrames フレームまで読む。3チャンネル以上はステレオにする（ミキサーがステレオまでのため）。
    /// </summary>
    public static LoadedAudio ReadAll(ISampleProvider source, long maxFrames)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(maxFrames);
        int channels = source.WaveFormat.Channels;
        int rate = source.WaveFormat.SampleRate;
        long maxSamples = maxFrames * channels;
        var data = new List<float>();
        var buffer = new float[Math.Max(channels, 4096 / channels * channels)];
        while (data.Count < maxSamples)
        {
            int want = (int)Math.Min(buffer.Length, maxSamples - data.Count);
            int read = source.Read(buffer.AsSpan(0, want));
            if (read <= 0)
            {
                break;
            }

            data.AddRange(buffer.AsSpan(0, read));
        }

        float[] samples = data.ToArray();
        if (channels <= 2)
        {
            return new LoadedAudio(samples, rate, channels);
        }

        var stereo = new float[samples.Length / channels * 2];
        ChannelMapper.Map(samples, channels, stereo, 2);
        return new LoadedAudio(stereo, rate, 2);
    }
}
