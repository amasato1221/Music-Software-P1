using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Shortcuts;

/// <summary>キーの一覧の1行（ヘルプ → キーの一覧、Issue #182）。</summary>
/// <param name="Scope">場所の表示名（「シーケンサー」「アプリ全体」など）</param>
/// <param name="Name">操作の名前</param>
/// <param name="KeyText">キー（"Ctrl+Y, Ctrl+Shift+Z"。なしは空文字）</param>
/// <param name="MidiText">MIDI コマンド（なしは空文字）</param>
public sealed record ShortcutKeyRow(string Scope, string Name, string KeyText, string MidiText);

/// <summary>
/// 「ヘルプ → キーの一覧」に出す、今の割り当ての読むだけの一覧を作る（Issue #182、詳細設計書 2.9.1）。
/// キー割り当て画面と違い、キーか MIDI のある操作だけを出し、表示中のモードの操作を先に、アプリ全体の操作を後に並べる。
/// </summary>
public static class ShortcutKeyList
{
    /// <summary>一覧の行を作る。</summary>
    /// <param name="bindings">今の割り当て</param>
    /// <param name="modeId">表示中のモードID（null は「アプリ全体」だけ）</param>
    /// <param name="allModes">すべてのモードの操作を出すか（false なら表示中のモードとアプリ全体だけ）</param>
    public static IReadOnlyList<ShortcutKeyRow> Build(ShortcutBindings bindings, string? modeId, bool allModes)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ShortcutCatalog catalog = bindings.Catalog;
        var rows = new List<(int Order, int Index, ShortcutKeyRow Row)>();
        for (int i = 0; i < catalog.Commands.Count; i++)
        {
            ShortcutCommand command = catalog.Commands[i];
            bool isApp = command.Scope == ModeIds.App;
            bool isCurrent = modeId is not null && command.Scope == modeId;
            if (!allModes && !isApp && !isCurrent)
            {
                continue;
            }

            IReadOnlyList<KeyChord> keys = bindings.KeysOf(command.Id);
            MidiTrigger? midi = bindings.MidiOf(command.Id);
            if (keys.Count == 0 && midi is null)
            {
                continue;
            }

            string keyText = keys.Count == 0 ? string.Empty : ShortcutBindings.FormatKeys(keys);
            string midiText = midi?.DisplayText ?? string.Empty;

            // 並び：表示中のモード → ほかのモード → アプリ全体（同じ場所の中は一覧の順）
            int order = isCurrent ? 0 : isApp ? 2 : 1;
            rows.Add((order, i, new ShortcutKeyRow(catalog.ScopeName(command.Scope), command.Name, keyText, midiText)));
        }

        return rows.OrderBy(r => r.Order).ThenBy(r => r.Index).Select(r => r.Row).ToList();
    }

    /// <summary>
    /// 割り当てに使えない（鍵盤などに使う）キーの説明。表示中のモードとアプリ全体の分（allModes なら全部）を
    /// 「場所：キー … 理由」の形で返す。
    /// </summary>
    public static IReadOnlyList<string> ReservedNotes(ShortcutCatalog catalog, string? modeId, bool allModes)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var notes = new List<string>();
        foreach (ReservedKeys reserved in catalog.Reserved)
        {
            bool isApp = reserved.Scope == ModeIds.App;
            bool isCurrent = modeId is not null && reserved.Scope == modeId;
            if (!allModes && !isApp && !isCurrent)
            {
                continue;
            }

            string keys = reserved.Chord is { } chord
                ? chord.DisplayText
                : string.Join(" ", reserved.Keys.Select(k => new KeyChord(k).DisplayText));
            notes.Add($"{catalog.ScopeName(reserved.Scope)}：{keys} … {reserved.Reason}");
        }

        return notes;
    }
}
