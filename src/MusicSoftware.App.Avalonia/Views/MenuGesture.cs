using Avalonia.Input;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>
/// キー割り当てのキー（WPF と同じキー名の <see cref="KeyChord"/>）を、メニューに出すキー（KeyGesture）にする。
/// Mac では Ctrl を ⌘（Meta）にする（メニューには ⌘ の記号で表示される）。キーがない・Avalonia にないキー名なら null（キーを出さない）。
/// </summary>
internal static class MenuGesture
{
    /// <summary>変換する。</summary>
    public static KeyGesture? From(KeyChord? chord, OsKind os)
    {
        if (chord is null || !Enum.TryParse(chord.Key, ignoreCase: false, out Key key) || int.TryParse(chord.Key, out _))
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
}
