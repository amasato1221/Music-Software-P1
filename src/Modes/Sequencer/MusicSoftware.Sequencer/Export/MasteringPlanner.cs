namespace MusicSoftware.Sequencer.Export;

/// <summary>マスタリング補助の調整内容。</summary>
/// <param name="LowShelfDb">低域（200Hz 以下のシェルフ）の増減（dB）</param>
/// <param name="HighShelfDb">高域（5kHz 以上のシェルフ）の増減（dB）</param>
/// <param name="CompThresholdDb">コンプのしきい値（dBFS）</param>
/// <param name="CompRatio">コンプの比率（1 なら圧縮しない）</param>
/// <param name="GoalLufs">仕上がりの目標ラウドネス（LUFS。かかり具合を反映済み。無音なら -∞）</param>
/// <param name="CeilingDb">リミッターの上限（dBFS）</param>
public sealed record MasteringPlan(double LowShelfDb, double HighShelfDb, double CompThresholdDb, double CompRatio, double GoalLufs, double CeilingDb);

/// <summary>キャラクターごとの目標。</summary>
/// <param name="LowMinusMidDb">目標の低域−中域（dB）</param>
/// <param name="HighMinusMidDb">目標の高域−中域（dB）</param>
/// <param name="Ratio">かかり具合 100% のときのコンプ比率</param>
/// <param name="ThresholdOffsetDb">ラウドネスから見たしきい値の高さ（dB）</param>
public sealed record CharacterProfile(double LowMinusMidDb, double HighMinusMidDb, double Ratio, double ThresholdOffsetDb);

/// <summary>
/// 解析の結果と設定から、EQ・コンプ・目標音量を決める。
/// かかり具合 0 なら何も変えない設定、1 なら目標どおりの設定になる（途中は比例）。
/// </summary>
public static class MasteringPlanner
{
    /// <summary>低域シェルフの周波数（Hz）</summary>
    public const double LowShelfHz = 200;

    /// <summary>高域シェルフの周波数（Hz）</summary>
    public const double HighShelfHz = 5000;

    /// <summary>EQ の増減の上限（dB）</summary>
    public const double MaxEqDb = 4;

    /// <summary>リミッターの上限（dBFS）。MP3 にしても割れにくいよう 1dB 余裕を持たせる</summary>
    public const double CeilingDb = -1;

    /// <summary>選べる目標ラウドネス（LUFS）</summary>
    public static IReadOnlyList<double> Targets { get; } = new[] { -14.0, -11.0, -9.0 };

    /// <summary>キャラクターの目標を返す。</summary>
    public static CharacterProfile ProfileOf(MasteringCharacter character) => character switch
    {
        MasteringCharacter.Clear => new CharacterProfile(-1, -7, 1.5, 8),
        MasteringCharacter.Warm => new CharacterProfile(3, -13, 2, 6),
        MasteringCharacter.Punch => new CharacterProfile(3, -9, 3, 4),
        _ => new CharacterProfile(1, -10, 2, 6),
    };

    /// <summary>調整内容を決める。</summary>
    public static MasteringPlan Plan(AudioAnalysis analysis, MasteringOptions options)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(options);
        double amount = Math.Clamp(options.Amount, 0, 1);
        if (analysis.IsSilent)
        {
            // 無音なら何もしない（音量を上げると雑音だけが大きくなる）
            return new MasteringPlan(0, 0, 0, 1, double.NegativeInfinity, CeilingDb);
        }

        CharacterProfile profile = ProfileOf(options.Character);
        double low = Round1(EqGain(profile.LowMinusMidDb, analysis.LowMinusMidDb) * amount);
        double high = Round1(EqGain(profile.HighMinusMidDb, analysis.HighMinusMidDb) * amount);
        double ratio = 1 + ((profile.Ratio - 1) * amount);
        double threshold = analysis.IntegratedLufs + profile.ThresholdOffsetDb;
        double goal = analysis.IntegratedLufs + ((options.TargetLufs - analysis.IntegratedLufs) * amount);
        return new MasteringPlan(low, high, threshold, ratio, goal, CeilingDb);
    }

    /// <summary>目標との差を EQ の増減にする（上限 ±<see cref="MaxEqDb"/>）。</summary>
    internal static double EqGain(double target, double measured) => Math.Clamp(target - measured, -MaxEqDb, MaxEqDb);

    /// <summary>
    /// EQ・コンプの後の音量から、目標に合わせるための増減（dB）を求める。
    /// どちらかが無音なら 0。上げすぎ・下げすぎを防ぐため -20～+24dB に収める。
    /// </summary>
    public static double MakeupGainDb(double goalLufs, double measuredLufs)
    {
        if (double.IsNegativeInfinity(goalLufs) || double.IsNegativeInfinity(measuredLufs))
        {
            return 0;
        }

        return Math.Clamp(goalLufs - measuredLufs, -20, 24);
    }

    private static double Round1(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero) + 0.0;
}
