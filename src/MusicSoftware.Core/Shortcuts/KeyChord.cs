using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Shortcuts;

/// <summary>
/// キーの組み合わせ（修飾キー＋1つのキー）。キー名は WPF の Key 列挙の名前（"A"、"Space"、"OemComma" など）。
/// 保存用の文字列は "Ctrl+Shift+Alt+キー名"、画面表示用は <see cref="DisplayText"/>。
/// </summary>
/// <param name="Key">キー名</param>
/// <param name="Ctrl">Ctrl を押すか</param>
/// <param name="Shift">Shift を押すか</param>
/// <param name="Alt">Alt を押すか</param>
public sealed record KeyChord(string Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    // 修飾キーだけのキー名（これだけでは割り当てられない）
    private static readonly HashSet<string> ModifierKeys = new(StringComparer.Ordinal)
    {
        "LeftCtrl", "RightCtrl", "LeftShift", "RightShift", "LeftAlt", "RightAlt", "LWin", "RWin", "System", "None",
    };

    // 画面に出すときの表記（ないものはキー名のまま）
    private static readonly Dictionary<string, string> DisplayNames = new(StringComparer.Ordinal)
    {
        ["OemComma"] = ",", ["OemPeriod"] = ".", ["OemMinus"] = "-", ["OemPlus"] = ";",
        ["OemQuestion"] = "/", ["Oem1"] = ":", ["Oem3"] = "@", ["Oem4"] = "[", ["Oem6"] = "]",
        ["Oem5"] = "\\", ["Oem7"] = "^", ["Oem102"] = "＼", ["Left"] = "←", ["Right"] = "→", ["Up"] = "↑", ["Down"] = "↓",
        ["Back"] = "BackSpace", ["Escape"] = "Esc", ["Return"] = "Enter", ["Next"] = "PageDown", ["Prior"] = "PageUp",
    };

    /// <summary>修飾キーだけ（Ctrl や Shift 単独）のキー名か。</summary>
    public static bool IsModifierKey(string key) => ModifierKeys.Contains(key);

    /// <summary>キー入力から作る。</summary>
    public static KeyChord From(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new KeyChord(key.Key, key.Ctrl, key.Shift, key.Alt);
    }

    /// <summary>
    /// 保存用の文字列（"Ctrl+Shift+Z" など）を読む。修飾キーは大文字小文字を問わない。
    /// </summary>
    /// <returns>読めた場合 true</returns>
    public static bool TryParse(string? text, out KeyChord chord)
    {
        chord = new KeyChord(string.Empty);
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string[] parts = text.Split('+');
        string key = parts[^1].Trim();
        if (key.Length == 0 || IsModifierKey(key))
        {
            return false;
        }

        bool ctrl = false, shift = false, alt = false;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].Trim().ToUpperInvariant())
            {
                case "CTRL":
                    ctrl = true;
                    break;
                case "SHIFT":
                    shift = true;
                    break;
                case "ALT":
                    alt = true;
                    break;
                default:
                    return false;
            }
        }

        chord = new KeyChord(key, ctrl, shift, alt);
        return true;
    }

    /// <summary>このキー入力と同じ組み合わせかどうか。</summary>
    public bool Matches(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.Key == Key && key.Ctrl == Ctrl && key.Shift == Shift && key.Alt == Alt;
    }

    /// <summary>このキーの組み合わせでキー入力を作り直す（押した・離した・繰り返しは元のまま）。</summary>
    public KeyInput ToInput(bool isDown, bool isRepeat) => new(Key, isDown, isRepeat, Ctrl, Shift, Alt);

    /// <summary>画面に出す表記（"Ctrl+," など）。</summary>
    public string DisplayText => Prefix() + (DisplayNames.TryGetValue(Key, out string? name) ? name : DisplayKey(Key));

    /// <summary>保存用の文字列。</summary>
    public override string ToString() => Prefix() + Key;

    // 数字キー "D1" は "1" と表示する
    private static string DisplayKey(string key) =>
        key.Length == 2 && key[0] == 'D' && char.IsAsciiDigit(key[1]) ? key[1..] : key;

    private string Prefix() => (Ctrl ? "Ctrl+" : string.Empty) + (Shift ? "Shift+" : string.Empty) + (Alt ? "Alt+" : string.Empty);
}
