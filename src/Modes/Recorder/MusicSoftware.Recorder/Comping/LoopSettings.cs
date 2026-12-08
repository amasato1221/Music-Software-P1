namespace MusicSoftware.Recorder.Comping;

/// <summary>
/// ループ録音の設定（テンポ・拍子・小節数・カウントイン・クリック・遅れ補正）。
/// 設定の保存にも使うので、プロパティは get/set にしている。
/// </summary>
public sealed class LoopSettings
{
    /// <summary>テンポの最小（BPM）</summary>
    public const int MinBpm = 40;

    /// <summary>テンポの最大（BPM）</summary>
    public const int MaxBpm = 240;

    /// <summary>1小節の拍数の最小</summary>
    public const int MinBeatsPerBar = 2;

    /// <summary>1小節の拍数の最大</summary>
    public const int MaxBeatsPerBar = 7;

    /// <summary>小節数の最小</summary>
    public const int MinBars = 1;

    /// <summary>小節数の最大</summary>
    public const int MaxBars = 16;

    /// <summary>カウントインの最大（小節）</summary>
    public const int MaxCountInBars = 2;

    /// <summary>遅れ補正の最大（ミリ秒）</summary>
    public const int MaxLatencyMs = 500;

    /// <summary>ループ1周の長さの上限（秒）。メモリを使いすぎないため。</summary>
    public const double MaxLoopSeconds = 120;

    /// <summary>テンポ（BPM、4分音符＝1拍）</summary>
    public int Bpm { get; set; } = 120;

    /// <summary>1小節の拍数</summary>
    public int BeatsPerBar { get; set; } = 4;

    /// <summary>ループの小節数</summary>
    public int Bars { get; set; } = 4;

    /// <summary>録音前のカウントイン（小節、0 でなし）</summary>
    public int CountInBars { get; set; } = 1;

    /// <summary>クリック（メトロノーム）を鳴らすか</summary>
    public bool ClickEnabled { get; set; } = true;

    /// <summary>遅れ補正（ミリ秒）。録音の頭からこの分を捨てて、聞こえた音とそろえる。</summary>
    public int LatencyMs { get; set; }

    /// <summary>区間を選ぶときに拍にそろえるか</summary>
    public bool SnapToBeat { get; set; } = true;

    /// <summary>伴奏ファイル（なければ null）</summary>
    public string? BackingFile { get; set; }

    /// <summary>1拍の長さ（秒）</summary>
    public double BeatSeconds => 60.0 / Bpm;

    /// <summary>ループ1周の長さ（秒）</summary>
    public double LoopSeconds => BeatSeconds * BeatsPerBar * Bars;

    /// <summary>範囲外の値を範囲内に収めた写しを返す。</summary>
    public LoopSettings Normalized()
    {
        var copy = new LoopSettings
        {
            Bpm = Math.Clamp(Bpm, MinBpm, MaxBpm),
            BeatsPerBar = Math.Clamp(BeatsPerBar, MinBeatsPerBar, MaxBeatsPerBar),
            Bars = Math.Clamp(Bars, MinBars, MaxBars),
            CountInBars = Math.Clamp(CountInBars, 0, MaxCountInBars),
            ClickEnabled = ClickEnabled,
            LatencyMs = Math.Clamp(LatencyMs, 0, MaxLatencyMs),
            SnapToBeat = SnapToBeat,
            BackingFile = string.IsNullOrWhiteSpace(BackingFile) ? null : BackingFile,
        };
        return copy;
    }

    /// <summary>ループ1周が上限（120秒）以内か</summary>
    public bool IsLoopLengthAllowed => LoopSeconds <= MaxLoopSeconds;

    /// <summary>1拍のフレーム数</summary>
    public long BeatFrames(int sampleRate) => (long)Math.Round(BeatSeconds * sampleRate);

    /// <summary>ループ1周のフレーム数</summary>
    public long LoopFrames(int sampleRate) => BeatFrames(sampleRate) * BeatsPerBar * Bars;

    /// <summary>カウントインのフレーム数</summary>
    public long CountInFrames(int sampleRate) => BeatFrames(sampleRate) * BeatsPerBar * CountInBars;

    /// <summary>遅れ補正のフレーム数</summary>
    public long LatencyFrames(int sampleRate) => (long)Math.Round(LatencyMs / 1000.0 * sampleRate);
}
