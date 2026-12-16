namespace MusicSoftware.Core.Accessibility;

/// <summary>
/// 読み上げソフト（ナレーター・VoiceOver など）に渡す名前の決まり（Issue #126）。
/// 自作の部品は画面に文字がないため、名前の指定がなければ部品の種類を表す既定の名前を使う。
/// </summary>
public static class AccessibleName
{
    /// <summary>つまみの既定の名前</summary>
    public const string Knob = "つまみ";

    /// <summary>ピアノロールの既定の名前</summary>
    public const string PianoRoll = "ピアノロール";

    /// <summary>
    /// 指定された名前があればそれを、なければ（null・空・空白だけ）既定の名前を返す。
    /// </summary>
    /// <param name="name">AutomationProperties.Name などで指定された名前</param>
    /// <param name="fallback">指定がないときに使う名前</param>
    public static string OrDefault(string? name, string fallback) =>
        string.IsNullOrWhiteSpace(name) ? fallback : name;
}
