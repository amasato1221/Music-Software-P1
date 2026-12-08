using System.Globalization;

namespace MusicSoftware.Sequencer.Automation;

/// <summary>
/// オートメーションできるパラメーターの情報。値は 0～1 の正規化値でやり取りし、表示のときだけ実際の単位に直す。
/// </summary>
/// <param name="Id">ID（"track.volume" など）</param>
/// <param name="DisplayName">表示名（「音量」など）</param>
/// <param name="DefaultValue">レーンを作ったときの最初の値（0～1）</param>
/// <param name="Format">正規化値を表示用の文字列にする</param>
public sealed record AutomationParameterInfo(string Id, string DisplayName, double DefaultValue, Func<double, string> Format);

/// <summary>
/// パラメーターの ID の決まりと、シーケンサー自身が持つパラメーター（音量・パン）。
/// ID はミキサーと共通（docs/02_詳細設計書.md「オートメーション」の節）。
/// </summary>
public static class AutomationParameters
{
    /// <summary>トラックの音量（0～1 の線形。SequencerTrack.Volume と同じ）</summary>
    public const string Volume = "track.volume";

    /// <summary>トラックのパン（0=左、0.5=中央、1=右。SequencerTrack.Pan と同じ）</summary>
    public const string Pan = "track.pan";

    /// <summary>インサートエフェクトのパラメーターの ID の頭（"insert.{スロット}.{キー}"）</summary>
    public const string InsertPrefix = "insert.";

    /// <summary>センドの ID の頭（"send.{バス}.level"）</summary>
    public const string SendPrefix = "send.";

    /// <summary>音量</summary>
    public static AutomationParameterInfo VolumeInfo { get; } = new(Volume, "音量", 0.8, FormatVolume);

    /// <summary>パン</summary>
    public static AutomationParameterInfo PanInfo { get; } = new(Pan, "パン", 0.5, FormatPan);

    /// <summary>シーケンサー自身が持つパラメーター（音量・パン）</summary>
    public static IReadOnlyList<AutomationParameterInfo> BuiltIn { get; } = new[] { VolumeInfo, PanInfo };

    /// <summary>インサートエフェクトのパラメーターの ID を作る。</summary>
    /// <param name="slot">スロット番号（0から）</param>
    /// <param name="key">エフェクトのパラメーターのキー（"mix" など）</param>
    public static string Insert(int slot, string key) => string.Create(CultureInfo.InvariantCulture, $"{InsertPrefix}{slot}.{key}");

    /// <summary>センドの量の ID を作る。</summary>
    /// <param name="bus">バス番号（0から）</param>
    public static string Send(int bus) => string.Create(CultureInfo.InvariantCulture, $"{SendPrefix}{bus}.level");

    /// <summary>シーケンサー自身が反映するパラメーター（音量・パン）か。それ以外はミキサーへ渡す。</summary>
    public static bool IsBuiltIn(string id) => id is Volume or Pan;

    /// <summary>音量を dB で表す（0 は -∞）。</summary>
    public static string FormatVolume(double value)
    {
        if (value <= 0)
        {
            return "-∞ dB";
        }

        double db = 20 * Math.Log10(Math.Min(value, 1));
        return db.ToString("0.0", CultureInfo.InvariantCulture) + " dB";
    }

    /// <summary>パンを「L50」「C」「R30」のように表す（左右それぞれ 0～100）。</summary>
    public static string FormatPan(double value)
    {
        int amount = (int)Math.Round((Math.Clamp(value, 0, 1) - 0.5) * 200);
        if (amount == 0)
        {
            return "C";
        }

        return amount < 0
            ? "L" + (-amount).ToString(CultureInfo.InvariantCulture)
            : "R" + amount.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>そのほかのパラメーターの表示（%）。</summary>
    public static string FormatPercent(double value) =>
        Math.Round(Math.Clamp(value, 0, 1) * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
}
