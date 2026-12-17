using Avalonia.Input;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Shared.Avalonia.Input;

/// <summary>
/// Avalonia のキー入力を、モードとキー割り当てが使う形（WPF の Key の名前）にする（Mac対応設計書 3.10）。
/// Mac では ⌘（Command）を Ctrl として扱い、保存形式は変えない（例：元に戻す Ctrl+Z を Mac では ⌘Z で押す）。
/// </summary>
public static class KeyMapping
{
    // Avalonia と WPF で同じ値に別名があるキーのうち、WPF の名前と違うもの（保存したキー割り当てと合わせる）
    private static readonly Dictionary<Key, string> WpfNames = new()
    {
        [Key.OemSemicolon] = "Oem1",
        [Key.OemPipe] = "Oem5",
        [Key.OemCloseBrackets] = "Oem6",
        [Key.OemQuotes] = "Oem7",
        [Key.OemBackslash] = "Oem102",
        [Key.PageUp] = "Prior",
        [Key.PageDown] = "Next",
        [Key.CapsLock] = "Capital",
    };

    /// <summary>キーの名前（WPF の Key 列挙の名前）。</summary>
    public static string KeyName(Key key) => WpfNames.TryGetValue(key, out string? name) ? name : key.ToString();

    /// <summary>Ctrl として扱う修飾キーが押されているか（Windows・その他は Ctrl、Mac は ⌘）。</summary>
    public static bool IsCtrl(KeyModifiers modifiers, OsKind os) =>
        os == OsKind.MacOS ? modifiers.HasFlag(KeyModifiers.Meta) : modifiers.HasFlag(KeyModifiers.Control);

    /// <summary>モードへ渡すキー入力を作る。</summary>
    public static KeyInput ToKeyInput(Key key, KeyModifiers modifiers, bool isDown, bool isRepeat, OsKind os) =>
        new(KeyName(key), isDown, isRepeat, IsCtrl(modifiers, os), modifiers.HasFlag(KeyModifiers.Shift), modifiers.HasFlag(KeyModifiers.Alt));

    /// <summary>キー割り当ての登録に使うキーの組み合わせを作る。</summary>
    public static KeyChord ToKeyChord(Key key, KeyModifiers modifiers, OsKind os) =>
        new(KeyName(key), IsCtrl(modifiers, os), modifiers.HasFlag(KeyModifiers.Shift), modifiers.HasFlag(KeyModifiers.Alt));

    /// <summary>
    /// キー割り当ての組み合わせを、メニューに出す KeyGesture にする（Issue #182）。Mac では Ctrl を ⌘（Meta）にする。
    /// Avalonia にないキー名は null。
    /// </summary>
    public static KeyGesture? ToKeyGesture(KeyChord chord, OsKind os)
    {
        ArgumentNullException.ThrowIfNull(chord);
        if (!Enum.TryParse(chord.Key, ignoreCase: false, out Key key) || int.TryParse(chord.Key, out _))
        {
            return null;
        }

        KeyModifiers modifiers = KeyModifiers.None;
        if (chord.Ctrl)
        {
            modifiers |= os == OsKind.MacOS ? KeyModifiers.Meta : KeyModifiers.Control;
        }

        if (chord.Shift)
        {
            modifiers |= KeyModifiers.Shift;
        }

        if (chord.Alt)
        {
            modifiers |= KeyModifiers.Alt;
        }

        return new KeyGesture(key, modifiers);
    }

    /// <summary>
    /// メニューなどに出すキーの表記を OS に合わせる。Mac では「Ctrl+」を ⌘、「Shift+」を ⇧、「Alt+」を ⌥ にする
    /// （例：Ctrl+Shift+Z → ⌘⇧Z）。Mac 以外はそのまま。空・null は空。
    /// </summary>
    public static string GestureText(string? text, OsKind os)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return os == OsKind.MacOS
            ? text.Replace("Ctrl+", "⌘", StringComparison.Ordinal)
                .Replace("Shift+", "⇧", StringComparison.Ordinal)
                .Replace("Alt+", "⌥", StringComparison.Ordinal)
            : text;
    }
}

/// <summary>
/// キーの押しっぱなし（自動の繰り返し）を見分ける。Avalonia のキー入力には繰り返しの印がないため、
/// 離す前に同じキーがもう一度押されたら繰り返しとみなす。
/// </summary>
public sealed class KeyRepeatTracker
{
    private readonly HashSet<Key> _down = new();

    /// <summary>押された。繰り返しなら true。</summary>
    public bool OnDown(Key key) => !_down.Add(key);

    /// <summary>離された。</summary>
    public void OnUp(Key key) => _down.Remove(key);

    /// <summary>すべて離したことにする（ウィンドウの切り替えなどで離したことが届かないとき）。</summary>
    public void Reset() => _down.Clear();
}
