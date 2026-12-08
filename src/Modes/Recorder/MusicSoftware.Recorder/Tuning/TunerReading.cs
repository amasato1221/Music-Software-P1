using MusicSoftware.Audio.Music;

namespace MusicSoftware.Recorder.Tuning;

/// <summary>チューナーの表示内容。</summary>
/// <param name="Frequency">周波数 (Hz)</param>
/// <param name="Note">一番近いノート番号</param>
/// <param name="Cents">そのノートからのずれ（セント、-50～+50）</param>
public readonly record struct TunerReading(double Frequency, int Note, double Cents)
{
    /// <summary>音名（例 "A4"）</summary>
    public string NoteName => NoteUtil.ToName(Note);

    /// <summary>周波数からチューナーの表示内容を作る。</summary>
    public static TunerReading FromFrequency(double frequency)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(frequency, 0);
        double note = 69 + 12 * Math.Log2(frequency / 440.0);
        int nearest = (int)Math.Round(note);
        return new TunerReading(frequency, nearest, (note - nearest) * 100);
    }
}
