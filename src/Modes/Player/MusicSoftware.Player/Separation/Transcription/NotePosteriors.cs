
namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>
/// 採譜モデルの出力（フレームごと・半音ごとの確からしさ 0～1）。
/// 1フレームは <see cref="BasicPitch.FrameSeconds"/> 秒、列はノート番号 <see cref="BasicPitch.LowestNote"/> から半音ずつ。
/// </summary>
public sealed class NotePosteriors
{
    /// <summary>作成する。</summary>
    /// <param name="frameCount">フレーム数</param>
    /// <param name="pitchCount">半音の数（Basic Pitch は 88）</param>
    /// <param name="frames">音が鳴っている確からしさ [フレーム × 半音]</param>
    /// <param name="onsets">音の出だしの確からしさ [フレーム × 半音]</param>
    public NotePosteriors(int frameCount, int pitchCount, float[] frames, float[] onsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pitchCount);
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(onsets);
        if (frames.Length != frameCount * pitchCount || onsets.Length != frameCount * pitchCount)
        {
            throw new ArgumentException("配列の長さがフレーム数×半音の数と違います。");
        }

        FrameCount = frameCount;
        PitchCount = pitchCount;
        Frames = frames;
        Onsets = onsets;
    }

    /// <summary>フレーム数</summary>
    public int FrameCount { get; }

    /// <summary>半音の数</summary>
    public int PitchCount { get; }

    /// <summary>音が鳴っている確からしさ（行優先）</summary>
    public float[] Frames { get; }

    /// <summary>音の出だしの確からしさ（行優先）</summary>
    public float[] Onsets { get; }
}

/// <summary>採譜した音符1つ（秒）。</summary>
/// <param name="StartSeconds">始まり（秒）</param>
/// <param name="EndSeconds">終わり（秒）</param>
/// <param name="Note">ノート番号</param>
/// <param name="Amplitude">強さ（0～1）</param>
public sealed record TranscribedNote(double StartSeconds, double EndSeconds, int Note, double Amplitude);
