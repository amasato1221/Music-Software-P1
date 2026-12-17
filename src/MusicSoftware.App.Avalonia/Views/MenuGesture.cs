using Avalonia.Input;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>
/// キー割り当てのキー（WPF と同じキー名の <see cref="KeyChord"/>）を、メニューに出すキー（KeyGesture）にする。
/// Mac では Ctrl を ⌘（Meta）にする（メニューには ⌘ の記号で表示される）。キーがない・Avalonia にないキー名なら null（キーを出さない）。
/// </summary>
internal static class MenuGesture
{
    /// <summary>変換する（中身は共通部品の <see cref="KeyMapping.ToKeyGesture"/>。モードの画面のメニューと同じ変換にする）。</summary>
    public static KeyGesture? From(KeyChord? chord, OsKind os) => chord is null ? null : KeyMapping.ToKeyGesture(chord, os);
}
