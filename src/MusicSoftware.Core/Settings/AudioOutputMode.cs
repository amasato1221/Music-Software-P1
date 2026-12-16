namespace MusicSoftware.Core.Settings;

/// <summary>音声出力の方式。</summary>
public enum AudioOutputMode
{
    /// <summary>標準（共有モード）。ほかのアプリの音も一緒に鳴る。</summary>
    Shared = 0,

    /// <summary>低遅延（排他モード）。遅れは小さいが、使っている間はほかのアプリの音が出ない。</summary>
    Exclusive = 1,

    /// <summary>ASIO（オーディオインターフェースのドライバー）。入力と出力を同じ装置で扱う。Windows のみ。</summary>
    Asio = 2,
}

/// <summary>設定画面に出す出力方式の選択肢。</summary>
/// <param name="Value">方式</param>
/// <param name="Name">表示名</param>
public sealed record AudioOutputModeChoice(AudioOutputMode Value, string Name)
{
    /// <summary>選択肢の一覧</summary>
    public static IReadOnlyList<AudioOutputModeChoice> All { get; } = new[]
    {
        new AudioOutputModeChoice(AudioOutputMode.Shared, "標準（共有モード）"),
        new AudioOutputModeChoice(AudioOutputMode.Exclusive, "低遅延（排他モード）"),
        new AudioOutputModeChoice(AudioOutputMode.Asio, "ASIO（オーディオインターフェース）"),
    };

    /// <summary>
    /// 設定画面に出す選択肢。ASIO ドライバーがなければ ASIO を出さない。
    /// </summary>
    /// <param name="hasAsioDrivers">ASIO ドライバーが入っているか</param>
    public static IReadOnlyList<AudioOutputModeChoice> Available(bool hasAsioDrivers) =>
        hasAsioDrivers ? All : All.Where(c => c.Value != AudioOutputMode.Asio).ToList();

    /// <summary>方式の選択肢を探す。定義にない値は標準（共有モード）。</summary>
    public static AudioOutputModeChoice Find(AudioOutputMode value) =>
        All.FirstOrDefault(c => c.Value == value) ?? All[0];

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>音の遅れの表示とお知らせの文面。</summary>
public static class AudioLatencyText
{
    /// <summary>
    /// 設定画面に出す今の遅れ。
    /// </summary>
    /// <param name="outputMs">出力の遅れ（ミリ秒）</param>
    /// <param name="inputMs">入力の遅れ（ミリ秒）。録音デバイスを開いていなければ null</param>
    /// <param name="mode">実際に鳴らしている方式</param>
    public static string Describe(double outputMs, double? inputMs, AudioOutputMode mode)
    {
        string name = ModeName(mode);
        int output = ToMs(outputMs);
        if (inputMs is double input)
        {
            int inMs = ToMs(input);
            return $"出力 {output}ms ＋ 入力 {inMs}ms ＝ 合計 {output + inMs}ms（{name}）";
        }

        return $"出力 {output}ms（{name}）。入力の遅れは録音中に表示されます";
    }

    /// <summary>
    /// 選んだ方式で開けなかったときのお知らせ。お知らせが要らなければ null。
    /// </summary>
    /// <param name="requested">設定で選んだ方式</param>
    /// <param name="active">実際に鳴らしている方式</param>
    public static string? FallbackMessage(AudioOutputMode requested, AudioOutputMode active)
    {
        if (requested == AudioOutputMode.Shared || requested == active)
        {
            return null;
        }

        return requested == AudioOutputMode.Asio
            ? "ASIO で開けなかったため、標準（共有モード）で鳴らしています。"
                + "ASIO ドライバーが入っているか、ほかのアプリが使っていないか、48kHz に対応しているかを確認してください。"
            : "低遅延（排他モード）で出力デバイスを開けなかったため、標準（共有モード）で鳴らしています。"
                + "ほかのアプリがデバイスを使っていないか、デバイスが 48kHz に対応しているかを確認してください。";
    }

    /// <summary>方式の短い名前（遅れの表示用）。</summary>
    private static string ModeName(AudioOutputMode mode) => mode switch
    {
        AudioOutputMode.Exclusive => "排他モード",
        AudioOutputMode.Asio => "ASIO",
        _ => "共有モード",
    };

    /// <summary>ミリ秒を四捨五入する（負の値は 0）。</summary>
    private static int ToMs(double ms) => (int)Math.Round(Math.Max(0, ms), MidpointRounding.AwayFromZero);
}
