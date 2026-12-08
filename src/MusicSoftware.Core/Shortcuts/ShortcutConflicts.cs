namespace MusicSoftware.Core.Shortcuts;

/// <summary>
/// 割り当ての重なり（衝突）を調べる（詳細設計書 2.9）。
/// 同じ場所、またはどちらかがアプリ全体のコマンドどうしで、同じキー・MIDI を使うと衝突とする。
/// </summary>
public static class ShortcutConflicts
{
    /// <summary>そのキーを使っている、ほかのコマンドを返す。</summary>
    /// <param name="bindings">今の割り当て</param>
    /// <param name="commandId">割り当てようとしているコマンド</param>
    /// <param name="chord">キー</param>
    public static IReadOnlyList<ShortcutCommand> FindKeyConflicts(ShortcutBindings bindings, string commandId, KeyChord chord)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ShortcutCommand target = Require(bindings, commandId);
        return bindings.Catalog.Commands
            .Where(c => c.Id != commandId && ShortcutCatalog.Overlaps(c.Scope, target.Scope) && bindings.KeysOf(c.Id).Contains(chord))
            .ToList();
    }

    /// <summary>その MIDI を使っている、ほかのコマンドを返す。</summary>
    public static IReadOnlyList<ShortcutCommand> FindMidiConflicts(ShortcutBindings bindings, string commandId, MidiTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ShortcutCommand target = Require(bindings, commandId);
        return bindings.Catalog.Commands
            .Where(c => c.Id != commandId && ShortcutCatalog.Overlaps(c.Scope, target.Scope) && trigger == bindings.MidiOf(c.Id))
            .ToList();
    }

    /// <summary>
    /// そのキーが割り当てに使えない（鍵盤やメニューに使う）なら理由を返す。使えるなら null。
    /// アプリ全体のコマンドはどのモードでも動くので、すべてのモードの鍵盤と比べる。
    /// </summary>
    public static string? FindReserved(ShortcutBindings bindings, string commandId, KeyChord chord)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ShortcutCommand target = Require(bindings, commandId);
        if (KeyChord.IsModifierKey(chord.Key))
        {
            return "Ctrl・Shift・Alt だけでは割り当てられません";
        }

        foreach (ReservedKeys reserved in bindings.Catalog.Reserved)
        {
            if (ShortcutCatalog.Overlaps(reserved.Scope, target.Scope) && reserved.Contains(chord))
            {
                return reserved.Reason;
            }
        }

        return null;
    }

    private static ShortcutCommand Require(ShortcutBindings bindings, string commandId) =>
        bindings.Catalog.Find(commandId) ?? throw new ArgumentException($"コマンド「{commandId}」はありません。", nameof(commandId));
}
