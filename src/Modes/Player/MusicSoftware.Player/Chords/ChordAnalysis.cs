using NAudio.Wave;

namespace MusicSoftware.Player.Chords;

/// <summary>
/// 曲全体を読み、コードの並びを作る（裏のスレッドで動く）。
/// 1. 読みながらモノラルにして 11kHz 前後に間引く（Decimator）
/// 2. フレームごとのクロマ（中高音域・ベース）を求める（ChromaExtractor。HPSS・基準ピッチ補正込み）
/// 3. 曲のキーを推定する（KeyEstimator）
/// 4. コードごとのそれらしさを求め（ChordRecognizer）、曲全体で一番自然な並びを選ぶ（ChordDecoder）
/// </summary>
public static class ChordAnalysis
{
    /// <summary>解析する。</summary>
    /// <param name="source">曲の音（読み終わるまで読む）</param>
    /// <param name="recognizer">照合</param>
    /// <param name="cancellationToken">中断</param>
    /// <param name="decoder">並びの選び方（null なら既定）</param>
    public static ChordTimeline Analyze(ISampleProvider source, ChordRecognizer recognizer, CancellationToken cancellationToken, ChordDecoder? decoder = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(recognizer);
        int channels = source.WaveFormat.Channels;
        int sampleRate = source.WaveFormat.SampleRate;
        var decimator = new Decimator(Decimator.FactorFor(sampleRate));
        var mono = new List<float>();
        var read = new float[4096 * channels];
        var block = new float[4096];

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = source.Read(read);
            int frames = count / channels;
            if (frames == 0)
            {
                break;
            }

            for (int f = 0; f < frames; f++)
            {
                float sum = 0;
                for (int ch = 0; ch < channels; ch++)
                {
                    sum += read[f * channels + ch];
                }

                block[f] = sum / channels;
            }

            decimator.Process(block.AsSpan(0, frames), mono);
        }

        ChromaFrames chroma = ChromaExtractor.Extract(mono, sampleRate / decimator.Factor, cancellationToken);
        if (chroma.Count == 0)
        {
            return ChordTimeline.Empty;
        }

        var silent = new bool[chroma.Count];
        var total = new double[12];
        for (int k = 0; k < chroma.Count; k++)
        {
            silent[k] = chroma.Rms[k] < recognizer.SilenceRms;
            if (!silent[k])
            {
                for (int i = 0; i < 12; i++)
                {
                    total[i] += chroma.Treble[k][i];
                }
            }
        }

        MusicalKey? key = KeyEstimator.Estimate(total);
        var scores = new double[chroma.Count][];
        for (int k = 0; k < chroma.Count; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            scores[k] = new double[recognizer.Candidates.Count];
            recognizer.Score(chroma.Treble[k], chroma.Bass[k], scores[k]);
        }

        int[] labels = (decoder ?? new ChordDecoder()).Decode(scores, silent, recognizer.Candidates, key, recognizer.MinScore, cancellationToken);
        return ChordTimeline.FromFrames(labels, recognizer.Candidates, chroma.Hop, smoothRadius: 0, minFrames: 1);
    }
}
