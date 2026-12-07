using NAudio.Wave;

namespace MusicSoftware.Player.Chords;

/// <summary>
/// 曲全体を読み、コードの並びを作る（裏のスレッドで動く）。
/// ChromaExtractor.DefaultFrameSize のかたまりを半分ずつずらしながら判定する。
/// </summary>
public static class ChordAnalysis
{
    /// <summary>解析する。</summary>
    /// <param name="source">曲の音（読み終わるまで読む）</param>
    /// <param name="recognizer">照合</param>
    /// <param name="cancellationToken">中断</param>
    public static ChordTimeline Analyze(ISampleProvider source, ChordRecognizer recognizer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(recognizer);
        int channels = source.WaveFormat.Channels;
        int sampleRate = source.WaveFormat.SampleRate;
        var extractor = new ChromaExtractor(sampleRate);
        int frameSize = extractor.FrameSize;
        int hopSize = frameSize / 2;
        TimeSpan hop = TimeSpan.FromSeconds((double)hopSize / sampleRate);

        var mono = new float[frameSize];
        var read = new float[hopSize * channels];
        var labels = new List<int>();
        int filled = 0;   // mono にたまっている数

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = source.Read(read);
            int frames = count / channels;
            if (frames == 0)
            {
                break;
            }

            // 前半を捨てて後ろに足す（かたまりを半分ずつずらす）
            if (filled + frames > frameSize)
            {
                int drop = filled + frames - frameSize;
                Array.Copy(mono, drop, mono, 0, filled - drop);
                filled -= drop;
            }

            for (int f = 0; f < frames; f++)
            {
                float sum = 0;
                for (int ch = 0; ch < channels; ch++)
                {
                    sum += read[f * channels + ch];
                }

                mono[filled++] = sum / channels;
            }

            float[] chroma = extractor.Compute(mono.AsSpan(0, filled), out double rms);
            labels.Add(recognizer.Recognize(chroma, rms));
        }

        return ChordTimeline.FromFrames(labels, recognizer.Candidates, hop);
    }
}
