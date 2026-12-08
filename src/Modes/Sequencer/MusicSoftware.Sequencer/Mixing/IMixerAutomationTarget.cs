namespace MusicSoftware.Sequencer.Mixing;

/// <summary>
/// オートメーションで動かせるパラメーター1つ。値の受け渡しは 0～1 の正規化値で行う。
/// </summary>
/// <param name="Id">ID（"track.volume"、"track.pan"、"send.{バス番号}.level"、"insert.{スロット番号}.{キー}"）</param>
/// <param name="Name">表示名</param>
/// <param name="Min">最小値（実際の値）</param>
/// <param name="Max">最大値（実際の値）</param>
/// <param name="Default">初期値（実際の値）</param>
public sealed record AutomatableParameter(string Id, string Name, double Min, double Max, double Default)
{
    /// <summary>実際の値を正規化値（0～1）にする。範囲外は端に収める。</summary>
    public double ToNormalized(double value) => Max <= Min ? 0 : Math.Clamp((value - Min) / (Max - Min), 0, 1);

    /// <summary>正規化値（0～1）を実際の値にする。範囲外は端に収める。</summary>
    public double FromNormalized(double normalized) => Min + (Math.Clamp(normalized, 0, 1) * (Max - Min));
}

/// <summary>
/// ミキサーのパラメーターをオートメーションから動かす入口（オートメーション担当との共通インターフェース）。
/// 詳細設計書「ミキサー」の節を参照。
/// </summary>
public interface IMixerAutomationTarget
{
    /// <summary>トラックの、オートメーションで動かせるパラメーターの一覧。トラックがなければ空。</summary>
    /// <param name="trackIndex">トラック番号（0から）</param>
    IReadOnlyList<AutomatableParameter> GetAutomatableParameters(int trackIndex);

    /// <summary>
    /// 正規化値（0～1）でパラメーターを設定する。音声スレッドからも呼べる。
    /// 設定は次にミキサーの設定が作り直される（編集される）まで有効。
    /// </summary>
    /// <param name="trackIndex">トラック番号（0から）</param>
    /// <param name="parameterId">ID</param>
    /// <param name="normalized">正規化値（0～1）</param>
    /// <returns>設定できたら true（トラックや ID が見つからなければ false）</returns>
    bool SetNormalized(int trackIndex, string parameterId, double normalized);
}

/// <summary>パラメーターの ID を作る・読む。</summary>
public static class MixerParameterIds
{
    /// <summary>トラックの音量</summary>
    public const string TrackVolume = "track.volume";

    /// <summary>トラックのパン</summary>
    public const string TrackPan = "track.pan";

    /// <summary>バスへの送る量の ID</summary>
    public static string SendLevel(int bus) => $"send.{bus}.level";

    /// <summary>インサートのパラメーターの ID</summary>
    public static string Insert(int slot, string key) => $"insert.{slot}.{key}";

    /// <summary>"send.{バス}.level" を読む。</summary>
    public static bool TryParseSend(string id, out int bus)
    {
        bus = -1;
        string[] parts = id.Split('.');
        return parts.Length == 3 && parts[0] == "send" && parts[2] == "level" && TryParseIndex(parts[1], out bus);
    }

    /// <summary>"insert.{スロット}.{キー}" を読む（キーには「.」を含んでよい）。</summary>
    public static bool TryParseInsert(string id, out int slot, out string key)
    {
        slot = -1;
        key = "";
        string[] parts = id.Split('.', 3);
        if (parts.Length == 3 && parts[0] == "insert" && parts[2].Length > 0 && TryParseIndex(parts[1], out slot))
        {
            key = parts[2];
            return true;
        }

        return false;
    }

    private static bool TryParseIndex(string text, out int value) =>
        int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value);
}
