using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;

namespace MusicSoftware.Core.Shortcuts;

/// <summary>
/// 割り当てられるコマンドと、割り当てに使えないキーの一覧（詳細設計書 2.9）。
/// 初期値のキーは、各モードが処理している「元のキー」と同じにする。
/// モードに新しいキー操作を足したときは、ここにも足すと利用者が変えられるようになる。
/// </summary>
public sealed class ShortcutCatalog
{
    /// <summary>サンプラーのモードID（ModeIds に定数がないため）</summary>
    public const string SamplerScope = "sampler";

    /// <summary>オーディオ編集のモードID（ModeIds に定数がないため）</summary>
    public const string AudioEditScope = "audioedit";

    // 鍵盤として使うキー（シンセ・シーケンサー・サンプラーの鍵盤）
    private static readonly string[] PianoKeys = { "A", "W", "S", "E", "D", "F", "T", "G", "Y", "H", "U", "J", "K", "O", "L", "P", "Z", "X" };

    // サンプラーのパッドのキー
    private static readonly string[] PadKeys = { "D1", "D2", "D3", "D4", "Q", "W", "E", "R", "A", "S", "D", "F", "Z", "X", "C", "V" };

    private readonly Dictionary<string, ShortcutCommand> _byId;

    /// <summary>一覧を直接指定して作る（試験や将来の追加用）。通常は <see cref="Create"/> を使う。</summary>
    public ShortcutCatalog(IReadOnlyList<ShortcutCommand> commands, IReadOnlyList<ReservedKeys> reserved, IReadOnlyDictionary<string, string> scopeNames)
    {
        Commands = commands;
        Reserved = reserved;
        ScopeNames = scopeNames;
        _byId = commands.ToDictionary(c => c.Id, StringComparer.Ordinal);
    }

    /// <summary>コマンドの一覧（画面の並び順）</summary>
    public IReadOnlyList<ShortcutCommand> Commands { get; }

    /// <summary>割り当てに使えないキー</summary>
    public IReadOnlyList<ReservedKeys> Reserved { get; }

    /// <summary>場所（モードID または ModeIds.App）の表示名</summary>
    public IReadOnlyDictionary<string, string> ScopeNames { get; }

    /// <summary>
    /// 一覧を作る。モード切替のコマンドは渡したモードの数だけ作る（初期値のキーは 9 番目まで Ctrl+数字とテンキーの数字）。
    /// </summary>
    /// <param name="modes">モードの ID と表示名（タブの並び順）</param>
    /// <remarks>使えないキーは Windows のもの（Alt+F4・メニューの Alt+文字）にする。OS に合わせるときは OS を渡す方を使う。</remarks>
    public static ShortcutCatalog Create(IReadOnlyList<(string Id, string Name)> modes) => Create(modes, OsKind.Windows);

    /// <summary>
    /// 一覧を作る（使えないキーを OS に合わせる）。Mac では ⌘Q（終了）・⌘W（ウィンドウを閉じる）・⌘H（隠す）を使えないキーにし、
    /// Mac にないメニューの Alt+文字は使えるようにする。Windows とその他（Linux）は Alt+F4 とメニューの Alt+文字（Issue #123）。
    /// ⌘ はキー割り当てでは Ctrl として保存するので、⌘Q は Ctrl+Q の組み合わせで表す。
    /// </summary>
    /// <param name="modes">モードの ID と表示名（タブの並び順）</param>
    /// <param name="os">動いている OS</param>
    public static ShortcutCatalog Create(IReadOnlyList<(string Id, string Name)> modes, OsKind os)
    {
        ArgumentNullException.ThrowIfNull(modes);
        var names = new Dictionary<string, string>(StringComparer.Ordinal) { [ModeIds.App] = "アプリ全体" };
        foreach ((string id, string name) in modes)
        {
            names[id] = name;
        }

        var list = new List<ShortcutCommand>();
        for (int i = 0; i < modes.Count; i++)
        {
            KeyChord[] keys = i < 9
                ? new[] { new KeyChord($"D{i + 1}", Ctrl: true), new KeyChord($"NumPad{i + 1}", Ctrl: true) }
                : Array.Empty<KeyChord>();
            list.Add(new ShortcutCommand($"App.Mode.{modes[i].Id}", ModeIds.App, $"「{modes[i].Name}」に切り替え", keys));
        }

        list.Add(App("App.NextMode", "次のモードへ", new KeyChord("Tab", Ctrl: true)));
        list.Add(App("App.PreviousMode", "前のモードへ", new KeyChord("Tab", Ctrl: true, Shift: true)));
        list.Add(App("App.Settings", "設定を開く", new KeyChord("OemComma", Ctrl: true)));
        list.Add(App("File.New", "新規", C("N")));
        list.Add(App("File.Open", "開く", C("O")));
        list.Add(App("File.Save", "保存", C("S")));
        list.Add(App("File.SaveAs", "名前を付けて保存", new KeyChord("S", Ctrl: true, Shift: true)));
        list.Add(new ShortcutCommand("File.Export", ModeIds.App, "書き出し", Array.Empty<KeyChord>()));
        list.Add(App("Edit.Undo", "元に戻す", new KeyChord("Z", Ctrl: true)));
        list.Add(new ShortcutCommand("Edit.Redo", ModeIds.App, "やり直し", new[] { new KeyChord("Y", Ctrl: true), new KeyChord("Z", Ctrl: true, Shift: true) }));
        list.Add(new ShortcutCommand("App.KeyAssign", ModeIds.App, "キー割り当てを開く", Array.Empty<KeyChord>()));
        list.Add(new ShortcutCommand("App.KeyList", ModeIds.App, "キーの一覧を開く", Array.Empty<KeyChord>()));
        list.Add(App("App.FindFeature", "機能を探す", new KeyChord("P", Ctrl: true, Shift: true)));
        list.Add(App("App.StopAllSound", "すべての音を止める", new KeyChord("OemPeriod", Ctrl: true)));

        string p = ModeIds.Player;
        list.Add(Cmd(p, "Player.PlayPause", "再生／一時停止", K("Space")));
        list.Add(Cmd(p, "Player.SeekBack", "少し戻る", K("Left")));
        list.Add(Cmd(p, "Player.SeekForward", "少し進む", K("Right")));
        list.Add(Cmd(p, "Player.Previous", "前の曲", C("Left")));
        list.Add(Cmd(p, "Player.Next", "次の曲", C("Right")));
        list.Add(Cmd(p, "Player.VolumeUp", "音量を上げる", K("Up")));
        list.Add(Cmd(p, "Player.VolumeDown", "音量を下げる", K("Down")));
        list.Add(Cmd(p, "Player.Mute", "ミュート", K("M")));
        list.Add(Cmd(p, "Player.Remove", "選んだ曲を一覧から外す", K("Delete")));
        list.Add(Cmd(p, "Player.PitchUp", "キーを半音上げる", new KeyChord("Up", Shift: true)));
        list.Add(Cmd(p, "Player.PitchDown", "キーを半音下げる", new KeyChord("Down", Shift: true)));
        list.Add(Cmd(p, "Player.PitchReset", "キーを元に戻す", new KeyChord("Home", Shift: true)));
        list.Add(Cmd(p, "Player.SpeedUp", "速度を上げる（0.05 倍）", new KeyChord("Right", Shift: true)));
        list.Add(Cmd(p, "Player.SpeedDown", "速度を下げる（0.05 倍）", new KeyChord("Left", Shift: true)));
        list.Add(Cmd(p, "Player.SpeedReset", "速度を元に戻す", new KeyChord("End", Shift: true)));

        string s = ModeIds.Sequencer;
        list.Add(Cmd(s, "Sequencer.PlayStop", "再生／停止", K("Space")));
        list.Add(Cmd(s, "Sequencer.Rewind", "先頭へ戻る", K("Home")));
        list.Add(Cmd(s, "Sequencer.Copy", "コピー", C("C")));
        list.Add(Cmd(s, "Sequencer.Cut", "切り取り", C("X")));
        list.Add(Cmd(s, "Sequencer.Paste", "貼り付け", C("V")));
        list.Add(Cmd(s, "Sequencer.SelectAll", "すべて選択", C("A")));
        list.Add(Cmd(s, "Sequencer.Duplicate", "選んだ音をすぐ後ろへ複製", C("D")));
        list.Add(Cmd(s, "Sequencer.Delete", "選んだ音を消す", K("Delete"), K("Back")));
        list.Add(Cmd(s, "Sequencer.Quantize", "クオンタイズ", K("Q")));
        list.Add(Cmd(s, "Sequencer.SplitClip", "音声クリップを再生位置で分割", C("T")));
        list.Add(Cmd(s, "Sequencer.TransposeUp", "半音上げる", K("Up")));
        list.Add(Cmd(s, "Sequencer.TransposeDown", "半音下げる", K("Down")));
        list.Add(Cmd(s, "Sequencer.OctaveUp", "1オクターブ上げる", new KeyChord("Up", Shift: true)));
        list.Add(Cmd(s, "Sequencer.OctaveDown", "1オクターブ下げる", new KeyChord("Down", Shift: true)));
        list.Add(Cmd(s, "Sequencer.NudgeLeft", "選んだ音を左へずらす", K("Left")));
        list.Add(Cmd(s, "Sequencer.NudgeRight", "選んだ音を右へずらす", K("Right")));
        list.Add(Cmd(s, "Sequencer.ClearSelection", "選択を解除（全画面中で選んだ音がなければ全画面を終える）", K("Escape")));
        list.Add(Cmd(s, "Sequencer.FullScreen", "打ち込み欄の全画面表示の切り替え", K("F11")));

        // ツールの切り替え。鍵盤に使う文字キー（A～P、Z/X）と重ならない数字キーにする（Issue #167）
        list.Add(Cmd(s, "Sequencer.ToolSelect", "選択ツール", K("D1")));
        list.Add(Cmd(s, "Sequencer.ToolPencil", "鉛筆ツール", K("D2")));
        list.Add(Cmd(s, "Sequencer.ToolEraser", "消しゴムツール", K("D3")));
        list.Add(Cmd(s, "Sequencer.ToolChord", "コードツール", K("D4")));

        list.Add(Cmd(AudioEditScope, "AudioEdit.PlayStop", "試聴／停止", K("Space")));

        // 楽器を構えたまま操作できるように（Issue #122）。MIDI のフットスイッチ（CC64 など）にも割り当てられる
        string r = ModeIds.Recorder;
        list.Add(Cmd(r, "Recorder.RecordStop", "録音開始／停止（テイク録音の画面ではループ録音）", K("R")));
        list.Add(Cmd(r, "Recorder.PauseResume", "録音の一時停止／再開", K("Space")));
        list.Add(Cmd(r, "Recorder.Tuner", "チューナーのオン／オフ", K("T")));

        // 鍵盤（A～P、Z/X、パッド）と重ならないキーにする。キー名 Prior/Next は PageUp/PageDown
        list.Add(Cmd(ModeIds.Synth, "Synth.PreviousPreset", "前のプリセット", K("Prior")));
        list.Add(Cmd(ModeIds.Synth, "Synth.NextPreset", "次のプリセット", K("Next")));
        list.Add(Cmd(SamplerScope, "Sampler.PreviousKit", "前のキットを開く", K("Prior")));
        list.Add(Cmd(SamplerScope, "Sampler.NextKit", "次のキットを開く", K("Next")));

        List<ReservedKeys> reserved = os == OsKind.MacOS ? MacAppReserved() : WindowsAppReserved();

        reserved.Add(new ReservedKeys(ModeIds.Synth, PianoKeys, true, null, "シンセの鍵盤に使います"));
        reserved.Add(new ReservedKeys(ModeIds.Sequencer, PianoKeys, true, null, "シーケンサーの鍵盤に使います"));
        reserved.Add(new ReservedKeys(SamplerScope, PianoKeys.Concat(PadKeys).Distinct().ToArray(), true, null, "サンプラーのパッド・鍵盤に使います"));

        return new ShortcutCatalog(list, reserved, names);
    }

    // Windows（とその他）のアプリ全体の使えないキー：閉じる（Alt+F4）とメニューを開く Alt+文字
    private static List<ReservedKeys> WindowsAppReserved()
    {
        var reserved = new List<ReservedKeys>
        {
            new(ModeIds.App, Array.Empty<string>(), false, new KeyChord("F4", Alt: true), "Windows の「閉じる」に使います"),
        };
        foreach (string menuKey in new[] { "F", "E", "V", "T", "H" })
        {
            reserved.Add(new ReservedKeys(ModeIds.App, Array.Empty<string>(), false, new KeyChord(menuKey, Alt: true), "メニューを開くのに使います"));
        }

        return reserved;
    }

    // Mac のアプリ全体の使えないキー：画面上部のメニューバーの終了・ウィンドウを閉じる・隠す（⌘ は Ctrl として表す）
    private static List<ReservedKeys> MacAppReserved() => new()
    {
        new(ModeIds.App, Array.Empty<string>(), false, new KeyChord("Q", Ctrl: true), "Mac の「終了」（⌘Q）に使います"),
        new(ModeIds.App, Array.Empty<string>(), false, new KeyChord("W", Ctrl: true), "Mac の「ウィンドウを閉じる」（⌘W）に使います"),
        new(ModeIds.App, Array.Empty<string>(), false, new KeyChord("H", Ctrl: true), "Mac の「隠す」（⌘H）に使います"),
    };

    /// <summary>ID からコマンドを探す。</summary>
    public ShortcutCommand? Find(string id) => _byId.GetValueOrDefault(id);

    /// <summary>場所の表示名（不明な場所は ID のまま）。</summary>
    public string ScopeName(string scope) => ScopeNames.TryGetValue(scope, out string? name) ? name : scope;

    /// <summary>2つの場所が同時に使われるか（同じモード、またはどちらかがアプリ全体）。</summary>
    public static bool Overlaps(string a, string b) => a == b || a == ModeIds.App || b == ModeIds.App;

    private static KeyChord K(string key) => new(key);

    private static KeyChord C(string key) => new(key, Ctrl: true);

    private static ShortcutCommand App(string id, string name, KeyChord key) => new(id, ModeIds.App, name, new[] { key });

    private static ShortcutCommand Cmd(string scope, string id, string name, params KeyChord[] keys) => new(id, scope, name, keys);
}
