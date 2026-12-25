using MusicSoftware.Audio.Analysis;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// 音声クリップを曲のテンポに合わせる操作（Issue #166。音声トラックの欄のクリップの右クリックメニューから使う）。
/// どれも元に戻せる。
/// </summary>
public sealed partial class SequencerViewModel
{
    /// <summary>元のテンポを自動で調べるときに使う長さ（秒。長い録音でも待たずに済むよう頭から最大でこれだけ）</summary>
    public const double TempoDetectSeconds = 60;

    /// <summary>
    /// クリップの元のテンポと「曲のテンポに合わせる」を変える（元に戻せる）。元のテンポは範囲に収めて丸め、分からない（null）なら合わせない。
    /// </summary>
    /// <param name="clip">クリップ</param>
    /// <param name="sourceTempo">元のテンポ（BPM。null で分からないことにする）</param>
    /// <param name="follow">曲のテンポに合わせるか</param>
    /// <returns>変わったら true</returns>
    public bool SetClipTempo(AudioClipRegion clip, double? sourceTempo, bool follow)
    {
        ArgumentNullException.ThrowIfNull(clip);
        double? tempo = AudioClipRegion.CleanTempo(sourceTempo);
        (double? Tempo, bool Follow) before = (clip.SourceTempo, clip.FollowTempo);
        (double? Tempo, bool Follow) after = (tempo, follow && tempo is not null);
        if (before == after)
        {
            return false;
        }

        string name = before.Follow == after.Follow
            ? "音声クリップの元のテンポの変更"
            : after.Follow ? "音声クリップを曲のテンポに合わせる" : "音声クリップのテンポ合わせをやめる";
        Apply(after);
        Document.History.RecordChange(name, before, after, Apply);
        return true;

        void Apply((double? Tempo, bool Follow) value)
        {
            clip.SourceTempo = value.Tempo;
            clip.FollowTempo = value.Follow;
            AudioClipEditor.Invalidate();
        }
    }

    /// <summary>「曲のテンポに合わせる」を切り替える（元のテンポが分からなければ何もしない）。</summary>
    /// <returns>変わったら true</returns>
    public bool ToggleClipFollowTempo(AudioClipRegion clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return clip.SourceTempo is not null && SetClipTempo(clip, clip.SourceTempo, !clip.FollowTempo);
    }

    /// <summary>
    /// クリップの音から元のテンポを自動で調べ、分かったら元のテンポにして曲のテンポに合わせる（元に戻せる）。
    /// 頭から最大 <see cref="TempoDetectSeconds"/> 秒を使う。読めない・分からないときはステータスバーに注意を出して false。
    /// </summary>
    public bool DetectClipTempo(AudioClipRegion clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (AudioClips.Get(clip.FilePath) is not { } data)
        {
            _context.Status.ReportWarning(AudioClips.LastError!);
            return false;
        }

        if (EstimateTempo(data, clip) is not double bpm)
        {
            _context.Status.ReportWarning($"「{clip.Name}」のテンポが分かりませんでした。右クリックの「元のテンポを選ぶ」で選んでください。");
            return false;
        }

        SetClipTempo(clip, bpm, follow: true);
        _context.Status.Report($"「{clip.Name}」の元のテンポを ♩={clip.SourceTempo:0.##} にして、曲のテンポに合わせました。");
        return true;
    }

    /// <summary>
    /// クリップの使う範囲の頭から最大 <see cref="TempoDetectSeconds"/> 秒の音でテンポを出す（小数 1 桁）。判定できなければ null。
    /// </summary>
    internal static double? EstimateTempo(AudioClipData data, AudioClipRegion clip)
    {
        int offset = (int)Math.Min(data.Frames, Math.Round(Math.Max(0, clip.OffsetSeconds) * data.SampleRate));
        double seconds = Math.Min(ClipStretch.UsedSeconds(data, clip), TempoDetectSeconds);
        int frames = (int)Math.Min(data.Frames - offset, Math.Floor(seconds * data.SampleRate));
        var mono = new float[Math.Max(0, frames)];
        ReadOnlySpan<float> samples = data.Samples;
        for (int f = 0; f < mono.Length; f++)
        {
            int i = (offset + f) * 2;
            mono[f] = (samples[i] + samples[i + 1]) * 0.5f;
        }

        TempoEstimate estimate = TempoDetector.Detect(OnsetEnvelope.Compute(mono, data.SampleRate));
        return estimate.Confidence > 0 ? Math.Round(estimate.Bpm, 1) : null;
    }

    /// <summary>
    /// 音声トラックの欄の x にあるクリップを選び、右クリックのメニューを作る（クリップがなければ空）。
    /// </summary>
    public IReadOnlyList<PianoRollMenuItem> ClipMenuAt(double x) =>
        AudioClipEditor.SelectAt(x) is { } clip ? ClipMenu.Build(this, clip) : Array.Empty<PianoRollMenuItem>();
}
