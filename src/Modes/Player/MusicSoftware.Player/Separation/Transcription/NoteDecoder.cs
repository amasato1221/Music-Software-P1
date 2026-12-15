
namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>音符の取り出し方の設定（既定値は Basic Pitch の predict と同じ）。</summary>
public sealed record NoteDecoderOptions
{
    /// <summary>音の出だしとみなす確からしさ</summary>
    public float OnsetThreshold { get; init; } = 0.5f;

    /// <summary>音が続いているとみなす確からしさ</summary>
    public float FrameThreshold { get; init; } = 0.3f;

    /// <summary>これ以下の長さ（フレーム）の音は捨てる（127.7ms ≒ 11 フレーム）</summary>
    public int MinNoteFrames { get; init; } = 11;

    /// <summary>確からしさが下がってから音を切るまでに待つフレーム数</summary>
    public int EnergyTolerance { get; init; } = 11;

    /// <summary>出だしの予測に加え、鳴っている確からしさの急な増え方も出だしとみなすか</summary>
    public bool InferOnsets { get; init; } = true;

    /// <summary>出だしから見つからなかった、続いている音も拾うか（melodia trick）</summary>
    public bool UseMelodiaTrick { get; init; } = true;

    /// <summary>これより低いノート番号は使わない（null は制限なし）</summary>
    public int? MinNote { get; init; }

    /// <summary>これより高いノート番号は使わない（null は制限なし）</summary>
    public int? MaxNote { get; init; }
}

/// <summary>
/// 採譜モデルの出力から音符を取り出す（basic_pitch の output_to_notes_polyphonic と同じ手順）。
/// </summary>
public static class NoteDecoder
{
    /// <summary>
    /// 音符を取り出す。並びは始まりの早い順（同じなら低い順）。
    /// </summary>
    public static IReadOnlyList<TranscribedNote> Decode(NotePosteriors posteriors, NoteDecoderOptions options)
    {
        ArgumentNullException.ThrowIfNull(posteriors);
        ArgumentNullException.ThrowIfNull(options);
        int n = posteriors.FrameCount;
        int p = posteriors.PitchCount;
        var frames = (float[])posteriors.Frames.Clone();
        var onsets = (float[])posteriors.Onsets.Clone();
        ConstrainPitch(frames, onsets, n, p, options.MinNote, options.MaxNote);
        if (options.InferOnsets)
        {
            InferOnsets(onsets, frames, n, p);
        }

        var remaining = (float[])frames.Clone();
        var events = new List<(int Start, int End, int Pitch, double Amplitude)>();

        // 出だしの山（前後のフレームより大きく、しきい値以上）を、後ろの時刻・高い音から順に見る
        for (int t = n - 2; t >= 1; t--)
        {
            for (int f = p - 1; f >= 0; f--)
            {
                float v = onsets[t * p + f];
                if (v < options.OnsetThreshold || !(v > onsets[(t - 1) * p + f] && v > onsets[(t + 1) * p + f]))
                {
                    continue;
                }

                AddFromOnset(t, f);
            }
        }

        if (options.UseMelodiaTrick)
        {
            AddRemaining();
        }

        return events
            .Select(e => new TranscribedNote(BasicPitch.FrameToSeconds(e.Start), BasicPitch.FrameToSeconds(e.End), e.Pitch + BasicPitch.LowestNote, e.Amplitude))
            .OrderBy(e => e.StartSeconds)
            .ThenBy(e => e.Note)
            .ToList();

        void AddFromOnset(int start, int f)
        {
            // 確からしさが続けて EnergyTolerance フレーム下がるところまでを音とする
            int i = start + 1;
            int k = 0;
            while (i < n - 1 && k < options.EnergyTolerance)
            {
                k = remaining[i * p + f] < options.FrameThreshold ? k + 1 : 0;
                i++;
            }

            i -= k;
            if (i - start <= options.MinNoteFrames)
            {
                return;
            }

            ClearAround(start, i, f);
            events.Add((start, i, f, Mean(frames, start, i, f)));
        }

        void AddRemaining()
        {
            while (true)
            {
                int best = ArgMax(remaining);
                if (best < 0 || remaining[best] <= options.FrameThreshold)
                {
                    return;
                }

                int mid = best / p;
                int f = best % p;
                remaining[best] = 0;

                // 前へ
                int i = mid + 1;
                int k = 0;
                while (i < n - 1 && k < options.EnergyTolerance)
                {
                    k = remaining[i * p + f] < options.FrameThreshold ? k + 1 : 0;
                    ClearAround(i, i + 1, f);
                    i++;
                }

                int end = i - 1 - k;

                // 後ろへ
                i = mid - 1;
                k = 0;
                while (i > 0 && k < options.EnergyTolerance)
                {
                    k = remaining[i * p + f] < options.FrameThreshold ? k + 1 : 0;
                    ClearAround(i, i + 1, f);
                    i--;
                }

                int start = i + 1 + k;
                if (end - start <= options.MinNoteFrames)
                {
                    continue;
                }

                events.Add((start, end, f, Mean(frames, start, end, f)));
            }
        }

        void ClearAround(int from, int to, int f)
        {
            for (int t = from; t < to; t++)
            {
                remaining[t * p + f] = 0;
                if (f < p - 1)
                {
                    remaining[t * p + f + 1] = 0;
                }

                if (f > 0)
                {
                    remaining[t * p + f - 1] = 0;
                }
            }
        }

        double Mean(float[] data, int from, int to, int f)
        {
            double sum = 0;
            for (int t = from; t < to; t++)
            {
                sum += data[t * p + f];
            }

            return sum / (to - from);
        }
    }

    /// <summary>範囲外の音の確からしさを 0 にする。</summary>
    internal static void ConstrainPitch(float[] frames, float[] onsets, int n, int p, int? minNote, int? maxNote)
    {
        int low = minNote is { } min ? Math.Clamp(min - BasicPitch.LowestNote, 0, p) : 0;
        int high = maxNote is { } max ? Math.Clamp(max - BasicPitch.LowestNote + 1, 0, p) : p;
        for (int t = 0; t < n; t++)
        {
            for (int f = 0; f < p; f++)
            {
                if (f < low || f >= high)
                {
                    frames[t * p + f] = 0;
                    onsets[t * p + f] = 0;
                }
            }
        }
    }

    /// <summary>
    /// 鳴っている確からしさが 1・2 フレーム前より大きく増えたところも出だしとみなす（basic_pitch の get_infered_onsets）。
    /// </summary>
    internal static void InferOnsets(float[] onsets, float[] frames, int n, int p)
    {
        const int diffs = 2;
        var diff = new float[n * p];
        float maxDiff = 0;
        float maxOnset = onsets.Length == 0 ? 0 : onsets.Max();
        for (int t = diffs; t < n; t++)
        {
            for (int f = 0; f < p; f++)
            {
                float current = frames[t * p + f];
                float d = Math.Min(current - frames[(t - 1) * p + f], current - frames[(t - 2) * p + f]);
                d = Math.Max(0, d);
                diff[t * p + f] = d;
                maxDiff = Math.Max(maxDiff, d);
            }
        }

        if (maxDiff <= 0)
        {
            return;
        }

        float scale = maxOnset / maxDiff;
        for (int i = 0; i < onsets.Length; i++)
        {
            onsets[i] = Math.Max(onsets[i], diff[i] * scale);
        }
    }

    private static int ArgMax(float[] data)
    {
        int best = -1;
        float max = float.NegativeInfinity;
        for (int i = 0; i < data.Length; i++)
        {
            if (data[i] > max)
            {
                max = data[i];
                best = i;
            }
        }

        return best;
    }
}
