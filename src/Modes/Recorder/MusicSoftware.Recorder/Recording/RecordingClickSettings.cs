using MusicSoftware.Core.Services;

namespace MusicSoftware.Recorder.Recording;

/// <summary>
/// 通常録音のメトロノーム・カウントイン・テンポ・拍子の設定（Issue #178）。
/// テイク録音の設定（LoopSettings）とは別に保存する。設定の保存にも使うので、プロパティは get/set にしている。
/// </summary>
public sealed class RecordingClickSettings
{
    /// <summary>テンポの最小（BPM）。テイク録音とそろえる。</summary>
    public const int MinBpm = 40;

    /// <summary>テンポの最大（BPM）。テイク録音とそろえる。</summary>
    public const int MaxBpm = 240;

    /// <summary>1小節の拍数の最小</summary>
    public const int MinBeatsPerBar = 2;

    /// <summary>1小節の拍数の最大</summary>
    public const int MaxBeatsPerBar = 7;

    /// <summary>カウントインの最大（小節）</summary>
    public const int MaxCountInBars = 2;

    /// <summary>録音中もメトロノームを鳴らすか（既定はオフ。今までどおりの録音のまま）</summary>
    public bool MetronomeEnabled { get; set; }

    /// <summary>録音前のカウントイン（小節、0 でなし。既定はなし）</summary>
    public int CountInBars { get; set; }

    /// <summary>テンポ（BPM、4分音符＝1拍）</summary>
    public int Bpm { get; set; } = 120;

    /// <summary>1小節の拍数</summary>
    public int BeatsPerBar { get; set; } = 4;

    /// <summary>メトロノームの音を鳴らすか（録音中に鳴らす、またはカウントインがある）</summary>
    public bool UsesClick => MetronomeEnabled || CountInBars > 0;

    /// <summary>範囲外の値を範囲内に収めた写しを返す。</summary>
    public RecordingClickSettings Normalized() => new()
    {
        MetronomeEnabled = MetronomeEnabled,
        CountInBars = Math.Clamp(CountInBars, 0, MaxCountInBars),
        Bpm = Math.Clamp(Bpm, MinBpm, MaxBpm),
        BeatsPerBar = Math.Clamp(BeatsPerBar, MinBeatsPerBar, MaxBeatsPerBar),
    };

    /// <summary>1拍のフレーム数</summary>
    public long BeatFrames(int sampleRate) => (long)Math.Round(60.0 / Bpm * sampleRate);

    /// <summary>カウントインのフレーム数</summary>
    public long CountInFrames(int sampleRate) => BeatFrames(sampleRate) * BeatsPerBar * CountInBars;

    /// <summary>
    /// 録音の頭で捨てるフレーム数。メトロノームを使うときだけ、カウントインの分と遅れ（出力＋入力）の分を捨てて、
    /// ファイルの頭を「聞こえた1拍目に合わせて弾いた音」にそろえる。使わないときは 0（今までどおり押した瞬間から録る）。
    /// </summary>
    /// <param name="sampleRate">入力のサンプリング周波数</param>
    /// <param name="latencyMs">出力の遅れ＋入力の遅れ（ミリ秒）。負なら 0 とみなす。</param>
    public long LeadInFrames(int sampleRate, double latencyMs)
    {
        if (!UsesClick)
        {
            return 0;
        }

        long latency = latencyMs > 0 ? (long)Math.Round(latencyMs / 1000.0 * sampleRate) : 0;
        return CountInFrames(sampleRate) + latency;
    }

    /// <summary>
    /// カウントイン中の位置（小節・拍、どちらも 1 から）。
    /// </summary>
    /// <param name="elapsedFrames">録音開始からのフレーム数</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    public (int Bar, int Beat) CountInPosition(long elapsedFrames, int sampleRate)
    {
        long beat = Math.Max(0, elapsedFrames) / BeatFrames(sampleRate);
        long last = (long)BeatsPerBar * CountInBars - 1;
        beat = Math.Min(beat, Math.Max(0, last));
        return ((int)(beat / BeatsPerBar) + 1, (int)(beat % BeatsPerBar) + 1);
    }
}

/// <summary>「曲のテンポに合わせる」の結果。</summary>
/// <param name="Applied">テンポを合わせたか</param>
/// <param name="Bpm">合わせたテンポ（合わせなかったときは今の値）</param>
/// <param name="BeatsPerBar">合わせた拍数（合わせられないときは今の値）</param>
/// <param name="Message">利用者に見せる説明</param>
public sealed record SongTempoMatchResult(bool Applied, int Bpm, int BeatsPerBar, string Message);

/// <summary>シーケンサーの曲のテンポ・拍子を、通常録音のテンポ・拍子に直す（Issue #178）。</summary>
public static class SongTempoMatcher
{
    /// <summary>曲のテンポを読めなかったときの説明</summary>
    public const string UnavailableMessage = "シーケンサーの曲のテンポを読めませんでした。";

    /// <summary>
    /// 曲のテンポ・拍子を録音の値に直す。テンポは整数に丸めて 40〜240 に収める。
    /// 拍子は4分音符の拍に直せて（例: 6/8 → 3拍）2〜7拍に入るときだけ合わせ、それ以外は今の拍数のままにする。
    /// </summary>
    /// <param name="song">曲のテンポ（読めないときは null）</param>
    /// <param name="currentBpm">今のテンポ</param>
    /// <param name="currentBeatsPerBar">今の拍数</param>
    public static SongTempoMatchResult Match(SongTempo? song, int currentBpm, int currentBeatsPerBar)
    {
        if (song is null || !double.IsFinite(song.Bpm) || song.Bpm <= 0)
        {
            return new SongTempoMatchResult(false, currentBpm, currentBeatsPerBar, UnavailableMessage);
        }

        int rounded = (int)Math.Round(song.Bpm, MidpointRounding.AwayFromZero);
        int bpm = Math.Clamp(rounded, RecordingClickSettings.MinBpm, RecordingClickSettings.MaxBpm);
        string message = $"曲のテンポ {bpm} に合わせました";
        if (bpm != rounded)
        {
            message += $"（曲は {rounded} ですが、録音のテンポは {RecordingClickSettings.MinBpm}〜{RecordingClickSettings.MaxBpm} です）";
        }

        int beats = currentBeatsPerBar;
        int quarters = song.Denominator > 0 ? song.Numerator * 4 / song.Denominator : 0;
        bool exact = song.Denominator > 0 && song.Numerator * 4 % song.Denominator == 0;
        if (exact && quarters >= RecordingClickSettings.MinBeatsPerBar && quarters <= RecordingClickSettings.MaxBeatsPerBar)
        {
            beats = quarters;
            message += $"。拍子は {beats} 拍にしました。";
        }
        else
        {
            message += $"。拍子 {song.Numerator}/{song.Denominator} は4分音符 2〜7 拍に直せないため、拍子は変えていません。";
        }

        return new SongTempoMatchResult(true, bpm, beats, message);
    }
}
