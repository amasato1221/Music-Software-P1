namespace MusicSoftware.Core.Shortcuts;

/// <summary>
/// 割り当てられる操作（コマンド）。
/// </summary>
/// <param name="Id">コマンドID（"Player.PlayPause" など。保存に使うので変えない）</param>
/// <param name="Scope">使える場所（モードID、またはアプリ全体なら ModeIds.App）</param>
/// <param name="Name">画面に出す名前</param>
/// <param name="DefaultKeys">初期値のキー（1つのコマンドに複数可。先頭がモードへ渡す「元のキー」）</param>
public sealed record ShortcutCommand(string Id, string Scope, string Name, IReadOnlyList<KeyChord> DefaultKeys);

/// <summary>
/// 割り当てに使えないキー（鍵盤やメニューに使うキー）。
/// </summary>
/// <param name="Scope">使えない場所（モードID、またはアプリ全体なら ModeIds.App）</param>
/// <param name="Keys">キー名</param>
/// <param name="AnyShift">true なら Shift の有無を問わない（Ctrl・Alt を押していないときだけ）。false なら <see cref="Chord"/> と完全に一致したときだけ</param>
/// <param name="Chord">AnyShift が false のときのキーの組み合わせ</param>
/// <param name="Reason">理由（画面に出す）</param>
public sealed record ReservedKeys(string Scope, IReadOnlyCollection<string> Keys, bool AnyShift, KeyChord? Chord, string Reason)
{
    /// <summary>このキーの組み合わせが含まれるか。</summary>
    public bool Contains(KeyChord chord)
    {
        ArgumentNullException.ThrowIfNull(chord);
        if (AnyShift)
        {
            return !chord.Ctrl && !chord.Alt && Keys.Contains(chord.Key);
        }

        return chord == Chord;
    }
}
