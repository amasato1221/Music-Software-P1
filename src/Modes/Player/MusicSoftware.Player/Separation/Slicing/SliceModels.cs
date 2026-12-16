using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Separation.Slicing;

/// <summary>
/// 自動で見つけた1音（切り出しの候補）。
/// </summary>
/// <param name="StartSeconds">開始（秒）</param>
/// <param name="EndSeconds">終了（秒）</param>
/// <param name="Label">種類の名前（「キック」「C2」など）</param>
/// <param name="GroupKey">似た音をまとめるときの鍵（同じ種類・同じ高さなら同じ）</param>
/// <param name="Strength">強さ（0～1。似た音から代表を選ぶのに使う）</param>
public sealed record SliceCandidate(double StartSeconds, double EndSeconds, string Label, string GroupKey, double Strength);

/// <summary>
/// 音の見つけ方の設定。範囲外の値は <see cref="Normalized"/> で範囲に収める。
/// </summary>
/// <param name="Sensitivity">感度（0～1。大きいほど小さな音も拾う）</param>
/// <param name="MinGapSeconds">音と音の最短の間隔（秒。これより近い音は1つにまとめる）</param>
/// <param name="MaxLengthSeconds">1音の最大の長さ（秒。サンプラーの1音の上限 30 秒まで）</param>
public sealed record SliceDetectionOptions(double Sensitivity, double MinGapSeconds, double MaxLengthSeconds)
{
    /// <summary>最短の間隔の下限（秒）</summary>
    public const double MinGapLower = 0.02;

    /// <summary>最短の間隔の上限（秒）</summary>
    public const double MinGapUpper = 1.0;

    /// <summary>最大の長さの下限（秒）</summary>
    public const double MaxLengthLower = 0.05;

    /// <summary>最大の長さの上限（秒。サンプラーの1音の上限 SampleBuffer.MaxSeconds と同じ）</summary>
    public const double MaxLengthUpper = 30;

    /// <summary>パートに合った既定値（ドラムは短く細かく、ベースは少し長め、ボーカル・その他はフレーズが入る長さ）</summary>
    public static SliceDetectionOptions DefaultFor(StemKind kind) => kind switch
    {
        StemKind.Drums => new(0.5, 0.05, 1.5),
        StemKind.Bass => new(0.5, 0.08, 2.0),
        _ => new(0.5, 0.15, 4.0),
    };

    /// <summary>値を範囲（感度 0～1、間隔 0.02～1 秒、長さ 0.05～30 秒）に収めたもの</summary>
    public SliceDetectionOptions Normalized() => new(
        Math.Clamp(Sensitivity, 0, 1),
        Math.Clamp(MinGapSeconds, MinGapLower, MinGapUpper),
        Math.Clamp(MaxLengthSeconds, MaxLengthLower, MaxLengthUpper));
}

/// <summary>種類の名前。</summary>
public static class SliceLabels
{
    private static readonly string[] PitchNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    /// <summary>高さが分からない音の名前</summary>
    public const string Unpitched = "音";

    /// <summary>ドラムの音の名前（GM ドラムのノート番号から）</summary>
    public static string Drum(int note) => note switch
    {
        DrumNotes.Kick => "キック",
        DrumNotes.Snare => "スネア",
        DrumNotes.ClosedHiHat => "ハイハット閉",
        DrumNotes.OpenHiHat => "ハイハット開",
        DrumNotes.LowTom => "低いタム",
        DrumNotes.HighTom => "高いタム",
        DrumNotes.Crash => "クラッシュ",
        DrumNotes.Ride => "ライド",
        _ => "ドラム",
    };

    /// <summary>音の高さの名前（MIDI ノート番号 60 → C4。0～127 に収めてから名前にする）</summary>
    public static string Pitch(int midiNote)
    {
        int note = Math.Clamp(midiNote, 0, 127);
        return PitchNames[note % 12] + (note / 12 - 1);
    }
}
