
namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>
/// 曲全体を窓に分けて採譜モデルに通し、出力をつなげる（basic_pitch の run_inference・unwrap_output と同じ手順）。
/// 頭に重なりの半分の無音を足し、窓どうしは 30 フレーム重ね、つなぐときは各窓の前後 15 フレームずつを捨てる。
/// </summary>
public static class NotePosteriorRunner
{
    /// <summary>窓の数</summary>
    public static int WindowCount(int sampleCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sampleCount);
        int padded = sampleCount + BasicPitch.OverlapSamples / 2;
        return (padded + BasicPitch.HopSamples - 1) / BasicPitch.HopSamples;
    }

    /// <summary>元の長さに対応するフレーム数</summary>
    public static int FrameCount(int sampleCount) => (int)Math.Floor(sampleCount * (double)BasicPitch.FramesPerSecond / BasicPitch.SampleRate);

    /// <summary>
    /// 計算する。
    /// </summary>
    /// <param name="model">採譜モデル</param>
    /// <param name="audio">22050Hz モノラル</param>
    /// <param name="progress">進み具合（0～1）</param>
    /// <param name="cancel">中止</param>
    public static NotePosteriors Run(INotePosteriorModel model, ReadOnlySpan<float> audio, IProgress<double>? progress, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(model);
        const int pitches = BasicPitch.PitchCount;
        const int windowFrames = BasicPitch.WindowFrames;
        const int trim = BasicPitch.OverlapFrames / 2;
        const int keep = windowFrames - 2 * trim;

        int windows = WindowCount(audio.Length);
        int total = FrameCount(audio.Length);
        var frames = new float[total * pitches];
        var onsets = new float[total * pitches];
        var window = new float[BasicPitch.WindowSamples];
        var outFrames = new float[windowFrames * pitches];
        var outOnsets = new float[windowFrames * pitches];
        int padding = BasicPitch.OverlapSamples / 2;

        for (int w = 0; w < windows; w++)
        {
            cancel.ThrowIfCancellationRequested();
            // 窓の頭（無音を足した後の位置）。足した無音の分を引いて元の位置にする
            int start = w * BasicPitch.HopSamples - padding;
            Array.Clear(window);
            for (int i = 0; i < window.Length; i++)
            {
                int source = start + i;
                if (source >= 0 && source < audio.Length)
                {
                    window[i] = audio[source];
                }
            }

            model.Run(window, outFrames, outOnsets);

            // 前後を捨てた残りを並べる。元の長さを超えた分は捨てる
            int destFrame = w * keep;
            int count = Math.Min(keep, total - destFrame);
            if (count > 0)
            {
                Array.Copy(outFrames, trim * pitches, frames, destFrame * pitches, count * pitches);
                Array.Copy(outOnsets, trim * pitches, onsets, destFrame * pitches, count * pitches);
            }

            progress?.Report((w + 1) / (double)windows);
        }

        return new NotePosteriors(total, pitches, frames, onsets);
    }
}
