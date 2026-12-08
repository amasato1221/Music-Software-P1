namespace MusicSoftware.Core.Shortcuts;

/// <summary>
/// 今のキー・MIDI の割り当て。初期値から変えたものだけを保存する（設定ファイルの "app" 区画の
/// KeyBindings・MidiBindings）。一覧にないコマンドIDの保存値は、消さずにそのまま持ち回る
/// （別の版で増えたコマンドの割り当てを失わないため）。
/// </summary>
public sealed class ShortcutBindings
{
    /// <summary>保存値でキーを並べるときの区切り</summary>
    public const char Separator = '|';

    private readonly Dictionary<string, IReadOnlyList<KeyChord>> _keys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MidiTrigger> _midi = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _unknownKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _unknownMidi = new(StringComparer.Ordinal);

    /// <summary>初期値の割り当てで作る。</summary>
    public ShortcutBindings(ShortcutCatalog catalog)
    {
        Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    /// <summary>コマンドの一覧</summary>
    public ShortcutCatalog Catalog { get; }

    /// <summary>
    /// 保存値を読む。読めない値は無視して初期値のままにする。
    /// </summary>
    /// <param name="keyBindings">コマンドID → キー（"Ctrl+Z|Ctrl+Y"。空文字は「なし」）</param>
    /// <param name="midiBindings">コマンドID → MIDI（"CC:0:20"。空文字は「なし」）</param>
    /// <returns>読めずに無視した値の数</returns>
    public int Load(IReadOnlyDictionary<string, string>? keyBindings, IReadOnlyDictionary<string, string>? midiBindings)
    {
        int invalid = 0;
        foreach (KeyValuePair<string, string> pair in keyBindings ?? new Dictionary<string, string>())
        {
            if (Catalog.Find(pair.Key) is null)
            {
                _unknownKeys[pair.Key] = pair.Value;
                continue;
            }

            if (TryParseKeys(pair.Value, out IReadOnlyList<KeyChord> keys))
            {
                _keys[pair.Key] = keys;
            }
            else
            {
                invalid++;
            }
        }

        foreach (KeyValuePair<string, string> pair in midiBindings ?? new Dictionary<string, string>())
        {
            if (Catalog.Find(pair.Key) is null)
            {
                _unknownMidi[pair.Key] = pair.Value;
            }
            else if (string.IsNullOrEmpty(pair.Value))
            {
                // 「なし」は初期値と同じなので何もしない
            }
            else if (MidiTrigger.TryParse(pair.Value, out MidiTrigger trigger))
            {
                _midi[pair.Key] = trigger;
            }
            else
            {
                invalid++;
            }
        }

        return invalid;
    }

    /// <summary>キーの保存値（初期値から変えたものと、一覧にないもの）。</summary>
    public Dictionary<string, string> ExportKeys()
    {
        var result = new Dictionary<string, string>(_unknownKeys, StringComparer.Ordinal);
        foreach (KeyValuePair<string, IReadOnlyList<KeyChord>> pair in _keys)
        {
            result[pair.Key] = string.Join(Separator, pair.Value.Select(k => k.ToString()));
        }

        return result;
    }

    /// <summary>MIDI の保存値（初期値＝なしから変えたものと、一覧にないもの）。</summary>
    public Dictionary<string, string> ExportMidi()
    {
        var result = new Dictionary<string, string>(_unknownMidi, StringComparer.Ordinal);
        foreach (KeyValuePair<string, MidiTrigger> pair in _midi)
        {
            result[pair.Key] = pair.Value.ToString();
        }

        return result;
    }

    /// <summary>コマンドの今のキー（一覧にないIDは空）。</summary>
    public IReadOnlyList<KeyChord> KeysOf(string commandId) =>
        _keys.TryGetValue(commandId, out IReadOnlyList<KeyChord>? keys)
            ? keys
            : Catalog.Find(commandId)?.DefaultKeys ?? Array.Empty<KeyChord>();

    /// <summary>コマンドの今の MIDI（なしは null）。</summary>
    public MidiTrigger? MidiOf(string commandId) => _midi.GetValueOrDefault(commandId);

    /// <summary>キーが初期値から変わっているか。</summary>
    public bool IsKeyCustomized(string commandId) => _keys.ContainsKey(commandId);

    /// <summary>MIDI が初期値（なし）から変わっているか。</summary>
    public bool IsMidiCustomized(string commandId) => _midi.ContainsKey(commandId);

    /// <summary>キーを設定する（重複は1つにまとめる）。初期値と同じになったら「変更なし」に戻す。</summary>
    public void SetKeys(string commandId, IEnumerable<KeyChord> keys)
    {
        ShortcutCommand command = Catalog.Find(commandId) ?? throw new ArgumentException($"コマンド「{commandId}」はありません。", nameof(commandId));
        KeyChord[] list = keys.Distinct().ToArray();
        if (list.SequenceEqual(command.DefaultKeys))
        {
            _keys.Remove(commandId);
        }
        else
        {
            _keys[commandId] = list;
        }
    }

    /// <summary>MIDI を設定する（null は「なし」）。</summary>
    public void SetMidi(string commandId, MidiTrigger? trigger)
    {
        if (Catalog.Find(commandId) is null)
        {
            throw new ArgumentException($"コマンド「{commandId}」はありません。", nameof(commandId));
        }

        if (trigger is null)
        {
            _midi.Remove(commandId);
        }
        else
        {
            _midi[commandId] = trigger;
        }
    }

    /// <summary>キーを初期値に戻す。</summary>
    public void ResetKeys(string commandId) => _keys.Remove(commandId);

    /// <summary>すべてを初期値に戻す（一覧にないIDの保存値も消す）。</summary>
    public void ResetAll()
    {
        _keys.Clear();
        _midi.Clear();
        _unknownKeys.Clear();
        _unknownMidi.Clear();
    }

    /// <summary>複製する（設定画面で編集し、OK のときだけ戻すため）。</summary>
    public ShortcutBindings Clone()
    {
        var copy = new ShortcutBindings(Catalog);
        foreach (KeyValuePair<string, IReadOnlyList<KeyChord>> pair in _keys)
        {
            copy._keys[pair.Key] = pair.Value;
        }

        foreach (KeyValuePair<string, MidiTrigger> pair in _midi)
        {
            copy._midi[pair.Key] = pair.Value;
        }

        foreach (KeyValuePair<string, string> pair in _unknownKeys)
        {
            copy._unknownKeys[pair.Key] = pair.Value;
        }

        foreach (KeyValuePair<string, string> pair in _unknownMidi)
        {
            copy._unknownMidi[pair.Key] = pair.Value;
        }

        return copy;
    }

    /// <summary>キーの一覧の表示（"Ctrl+Y, Ctrl+Shift+Z"。なしは "（なし）"）。</summary>
    public static string FormatKeys(IReadOnlyList<KeyChord> keys) =>
        keys.Count == 0 ? "（なし）" : string.Join(", ", keys.Select(k => k.DisplayText));

    private static bool TryParseKeys(string? text, out IReadOnlyList<KeyChord> keys)
    {
        keys = Array.Empty<KeyChord>();
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        var list = new List<KeyChord>();
        foreach (string part in text.Split(Separator))
        {
            if (!KeyChord.TryParse(part, out KeyChord chord))
            {
                return false;
            }

            list.Add(chord);
        }

        keys = list.Distinct().ToArray();
        return true;
    }
}
