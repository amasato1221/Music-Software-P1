using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Shortcuts;

/// <summary>キー入力の振り分け方</summary>
public enum KeyRouteKind
{
    /// <summary>割り当てと関係ないキー。そのままモードへ渡す</summary>
    PassThrough,

    /// <summary>モードのコマンドのキー。「元のキー」に読み替えてモードへ渡す</summary>
    Translated,

    /// <summary>アプリ全体のコマンド。シェルで実行する</summary>
    AppCommand,

    /// <summary>別のキーに付け替えた初期値のキー。どこへも渡さない</summary>
    Blocked,
}

/// <summary>キー入力の振り分け結果。</summary>
/// <param name="Kind">振り分け方</param>
/// <param name="Key">モードへ渡すキー（PassThrough・Translated のとき）</param>
/// <param name="CommandId">コマンドID（Translated・AppCommand のとき）</param>
public sealed record KeyRoute(KeyRouteKind Kind, KeyInput? Key, string? CommandId);

/// <summary>
/// 割り当てに従ってキー入力・MIDI を振り分ける（詳細設計書 2.8）。作成後は変わらないので、
/// 割り当てを変えたら作り直す。MIDI のスレッドからも読まれる。
/// </summary>
public sealed class ShortcutRouter
{
    private readonly Dictionary<(string Scope, KeyChord Chord), ShortcutCommand> _keys = new();
    private readonly Dictionary<(string Scope, MidiTrigger Trigger), ShortcutCommand> _midi = new();
    private readonly HashSet<(string Scope, KeyChord Chord)> _blocked = new();

    /// <summary>今の割り当てから作る。</summary>
    public ShortcutRouter(ShortcutBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        foreach (ShortcutCommand command in bindings.Catalog.Commands)
        {
            // モードのコマンドは「元のキー」がないと読み替えられないので使えない
            if (command.Scope != ModeIds.App && command.DefaultKeys.Count == 0)
            {
                continue;
            }

            foreach (KeyChord chord in bindings.KeysOf(command.Id))
            {
                // 同じ場所で重なったときは一覧で先のものを使う（設定画面では重ならないようにしている）
                _keys.TryAdd((command.Scope, chord), command);
            }

            if (bindings.MidiOf(command.Id) is MidiTrigger trigger)
            {
                _midi.TryAdd((command.Scope, trigger), command);
            }
        }

        // 付け替えて使われなくなった初期値のキーは、モードへ渡さない（元の操作が動かないように）
        foreach (ShortcutCommand command in bindings.Catalog.Commands)
        {
            foreach (KeyChord chord in command.DefaultKeys)
            {
                if (!_keys.ContainsKey((command.Scope, chord)))
                {
                    _blocked.Add((command.Scope, chord));
                }
            }
        }
    }

    /// <summary>
    /// キー入力を振り分ける。表示中のモードのコマンド、アプリ全体のコマンド、使われなくなった初期値、
    /// それ以外の順に調べる。
    /// </summary>
    /// <param name="key">キー入力</param>
    /// <param name="modeId">表示中のモードID</param>
    public KeyRoute Resolve(KeyInput key, string modeId)
    {
        ArgumentNullException.ThrowIfNull(key);
        KeyChord chord = KeyChord.From(key);
        if (_keys.TryGetValue((modeId, chord), out ShortcutCommand? command))
        {
            // 押したキーが初期値の1つならそのまま、違えば先頭の初期値に読み替える
            KeyChord original = command.DefaultKeys.Contains(chord) ? chord : command.DefaultKeys[0];
            return new KeyRoute(KeyRouteKind.Translated, original.ToInput(key.IsDown, key.IsRepeat), command.Id);
        }

        if (_keys.TryGetValue((ModeIds.App, chord), out command))
        {
            return new KeyRoute(KeyRouteKind.AppCommand, null, command.Id);
        }

        if (_blocked.Contains((modeId, chord)) || _blocked.Contains((ModeIds.App, chord)))
        {
            return new KeyRoute(KeyRouteKind.Blocked, null, null);
        }

        return new KeyRoute(KeyRouteKind.PassThrough, key, null);
    }

    /// <summary>MIDI のきっかけに合うコマンドを探す（表示中のモード、アプリ全体の順）。ないときは null。</summary>
    public ShortcutCommand? ResolveMidi(MidiTrigger trigger, string modeId)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        if (_midi.TryGetValue((modeId, trigger), out ShortcutCommand? command))
        {
            return command;
        }

        return _midi.GetValueOrDefault((ModeIds.App, trigger));
    }
}
