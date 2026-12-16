using MusicSoftware.AudioEdit.Audio;

namespace MusicSoftware.AudioEdit.Cut;

/// <summary>切り貼りページの操作の種類（Issue #170）。</summary>
public enum CutKind
{
    /// <summary>範囲だけ残す（前後を切る）</summary>
    KeepRange,

    /// <summary>範囲を消して詰める</summary>
    DeleteRange,

    /// <summary>範囲を無音にする（長さは変えない）</summary>
    SilenceRange,

    /// <summary>範囲でだんだん大きくする（範囲より前は無音にしない）</summary>
    FadeIn,

    /// <summary>範囲でだんだん小さくする（範囲より後ろは変えない）</summary>
    FadeOut,

    /// <summary>範囲の一番大きい所が <see cref="CutOperation.NormalizePeakDb"/> になるよう音量をそろえる</summary>
    Normalize,
}

/// <summary>
/// 切り貼りの1操作（変更しない値）。範囲はその操作をかける時点の音のフレーム（<see cref="Start"/> を含み <see cref="End"/> を含まない）。
/// </summary>
/// <param name="Kind">種類</param>
/// <param name="Start">範囲の始まり（フレーム）</param>
/// <param name="End">範囲の終わり（フレーム、含まない）</param>
public sealed record CutOperation(CutKind Kind, int Start, int End)
{
    /// <summary>音量をそろえるときの一番大きい所の大きさ（dBFS）</summary>
    public const double NormalizePeakDb = -1;

    /// <summary>音量をそろえるとき、変えないとみなす倍率の違い（約 0.001 dB）</summary>
    private const float GainTolerance = 1e-4f;

    /// <summary>
    /// 音にこの操作をかけた新しい音を返す（元の音は変えない）。範囲は音の長さに収める。
    /// 範囲が空のとき・音量をそろえる範囲が無音か、すでにそろっているときは、元の音をそのまま返す。
    /// </summary>
    public AudioClip Apply(AudioClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        int start = Math.Clamp(Start, 0, clip.FrameCount);
        int end = Math.Clamp(End, start, clip.FrameCount);
        if (end == start)
        {
            return clip;
        }

        ReadOnlySpan<float> data = clip.AsSpan();
        int s = start * AudioClip.Channels;
        int e = end * AudioClip.Channels;
        switch (Kind)
        {
            case CutKind.KeepRange:
                return AudioClip.FromStereo(data[s..e].ToArray());
            case CutKind.DeleteRange:
            {
                var result = new float[data.Length - (e - s)];
                data[..s].CopyTo(result);
                data[e..].CopyTo(result.AsSpan(s));
                return AudioClip.FromStereo(result);
            }

            case CutKind.SilenceRange:
            {
                float[] result = data.ToArray();
                Array.Clear(result, s, e - s);
                return AudioClip.FromStereo(result);
            }

            case CutKind.FadeIn:
            case CutKind.FadeOut:
            {
                float[] result = data.ToArray();
                int length = end - start;
                for (int f = 0; f < length; f++)
                {
                    // フェードインは 0 から、フェードアウトは 1 から始まり、範囲の終わりで反対の端になる
                    double t = length == 1 ? 1 : (double)f / (length - 1);
                    float gain = (float)(Kind == CutKind.FadeIn ? t : 1 - t);
                    int i = (start + f) * AudioClip.Channels;
                    result[i] *= gain;
                    result[i + 1] *= gain;
                }

                return AudioClip.FromStereo(result);
            }

            default:
            {
                float peak = 0f;
                foreach (float v in data[s..e])
                {
                    peak = Math.Max(peak, Math.Abs(v));
                }

                float gain = peak == 0f ? 1f : (float)(Math.Pow(10, NormalizePeakDb / 20) / peak);
                if (Math.Abs(gain - 1f) < GainTolerance)
                {
                    // 無音、またはすでにそろっている（0.001 dB 未満の違い）
                    return clip;
                }

                float[] result = data.ToArray();
                for (int i = s; i < e; i++)
                {
                    result[i] *= gain;
                }

                return AudioClip.FromStereo(result);
            }
        }
    }

    /// <summary>操作を順にかける。</summary>
    public static AudioClip ApplyAll(AudioClip clip, IEnumerable<CutOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(operations);
        AudioClip result = clip;
        foreach (CutOperation operation in operations)
        {
            result = operation.Apply(result);
        }

        return result;
    }
}

/// <summary>前後の無音を見つける（「前後の無音を自動で切る」用）。</summary>
public static class SilenceTrimmer
{
    /// <summary>無音とみなす大きさの既定値（dBFS）</summary>
    public const double DefaultThresholdDb = -50;

    /// <summary>音の前後に残す余白の既定値（ミリ秒）</summary>
    public const int DefaultMarginMilliseconds = 50;

    /// <summary>
    /// 左右どちらかが <paramref name="thresholdDb"/> を超える最初と最後のフレームを探し、前後に余白を付けた範囲を返す。
    /// 全部が無音なら null。
    /// </summary>
    /// <param name="clip">音</param>
    /// <param name="thresholdDb">無音とみなす大きさ（dBFS）</param>
    /// <param name="marginMilliseconds">前後に残す余白（ミリ秒、0 以上）</param>
    /// <returns>残す範囲（始まり、終わり（含まない））。全部が無音なら null</returns>
    public static (int Start, int End)? FindContent(AudioClip clip, double thresholdDb = DefaultThresholdDb, int marginMilliseconds = DefaultMarginMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(clip);
        float threshold = (float)Math.Pow(10, thresholdDb / 20);
        ReadOnlySpan<float> data = clip.AsSpan();
        int first = -1;
        int last = -1;
        for (int f = 0; f < clip.FrameCount; f++)
        {
            if (Math.Abs(data[f * 2]) > threshold || Math.Abs(data[f * 2 + 1]) > threshold)
            {
                if (first < 0)
                {
                    first = f;
                }

                last = f;
            }
        }

        if (first < 0)
        {
            return null;
        }

        int margin = Math.Max(0, marginMilliseconds) * AudioClip.SampleRate / 1000;
        return (Math.Max(0, first - margin), Math.Min(clip.FrameCount, last + 1 + margin));
    }
}
