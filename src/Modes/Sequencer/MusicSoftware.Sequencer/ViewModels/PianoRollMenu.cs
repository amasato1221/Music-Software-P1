using MusicSoftware.Core.Shortcuts;
namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// ピアノロールの右クリックメニューの1項目（画面の部品にする前の形。WPF 版と Mac 版で同じ中身を使い、単体テストもできるように分けている）。
/// </summary>
/// <param name="Header">表示する文字（区切り線なら空）</param>
/// <param name="Gesture">右に出すキーの表示（例 "Ctrl+D"。なければ null）</param>
/// <param name="Click">選んだときの処理（子を持つ項目・区切り線は null）</param>
/// <param name="Children">子の項目</param>
/// <param name="IsEnabled">選べるか</param>
/// <param name="IsSeparator">区切り線か</param>
public sealed record PianoRollMenuItem(
    string Header,
    string? Gesture,
    Action? Click,
    IReadOnlyList<PianoRollMenuItem> Children,
    bool IsEnabled = true,
    bool IsSeparator = false)
{
    /// <summary>区切り線</summary>
    public static PianoRollMenuItem Separator { get; } = new(string.Empty, null, null, Array.Empty<PianoRollMenuItem>(), IsSeparator: true);
}

/// <summary>ピアノロールの右クリックメニュー（Issue #167）。</summary>
public static class PianoRollMenu
{
    /// <summary>「強さ」で選べる値（大きい順）</summary>
    public static IReadOnlyList<int> Velocities { get; } = new[] { 127, 100, 80, 64, 40, 20 };

    /// <summary>「長さ」で選べる値（表示名とティック。4分音符＝480）</summary>
    public static IReadOnlyList<(string Label, long Ticks)> Lengths { get; } = new (string, long)[]
    {
        ("32分音符", 60),
        ("16分音符", 120),
        ("8分音符", 240),
        ("4分音符", 480),
        ("2分音符", 960),
        ("全音符", 1920),
    };

    /// <summary>
    /// メニューの項目を作る。音を選んでいないときは、選んだ音に対する項目を選べなくする（貼り付けはコピーした音があれば選べる）。
    /// </summary>
    /// <param name="vm">シーケンサーの画面</param>
    /// <param name="pasteTick">貼り付ける位置（右クリックした位置）</param>
    /// <param name="ctrlLabel">Ctrl キーの表示（Windows は "Ctrl"、Mac は "⌘"）</param>
    /// <param name="hints">
    /// 今のキー割り当ての表記元（Issue #182）。割り当てを持っていれば、右に出すキーを今の割り当てにする
    /// （キーを外したコマンドは表示なし）。null や割り当て未設定のときは初期値のキーを出す。
    /// </param>
    public static IReadOnlyList<PianoRollMenuItem> Build(SequencerViewModel vm, long pasteTick, string ctrlLabel = "Ctrl", ShortcutHints? hints = null)
    {
        ArgumentNullException.ThrowIfNull(vm);
        PianoRollViewModel roll = vm.PianoRoll;
        bool selected = roll.Selection.Count > 0;
        bool live = hints?.Bindings is not null;

        // 今の割り当てのキー（割り当てがなければ初期値の表記 fallback）。Ctrl は ctrlLabel に置き換える
        string? K(string commandId, string fallback)
        {
            string text = live ? hints!.KeyTextOf(commandId) : fallback;
            if (text.Length == 0)
            {
                return null;
            }

            return text.StartsWith("Ctrl+", StringComparison.Ordinal) ? $"{ctrlLabel}+{text["Ctrl+".Length..]}" : text;
        }

        var velocity = Velocities
            .Select(v => Item(v.ToString(System.Globalization.CultureInfo.InvariantCulture), null, () => roll.SetSelectedVelocity(v), selected))
            .ToList();
        var length = Lengths
            .Select(l => Item(l.Label, null, () => roll.SetSelectedLength(l.Ticks), selected))
            .ToList();

        return new[]
        {
            Item("切り取り", K("Sequencer.Cut", "Ctrl+X"), () => roll.Cut(), selected),
            Item("コピー", K("Sequencer.Copy", "Ctrl+C"), () => roll.Copy(), selected),
            Item("ここに貼り付け", K("Sequencer.Paste", "Ctrl+V"), () => roll.Paste(pasteTick), roll.HasClipboard),
            Item("複製（すぐ後ろへ）", K("Sequencer.Duplicate", "Ctrl+D"), () => roll.Duplicate(), selected),
            Item("削除", K("Sequencer.Delete", "Delete"), () => roll.DeleteSelection(), selected),
            PianoRollMenuItem.Separator,
            Item("クオンタイズ", K("Sequencer.Quantize", "Q"), () => roll.Quantize(), selected),
            new PianoRollMenuItem("強さ", null, null, velocity, selected),
            new PianoRollMenuItem("長さ", null, null, length, selected),
            PianoRollMenuItem.Separator,
            Item("1オクターブ上げる", K("Sequencer.OctaveUp", "Shift+↑"), () => roll.Transpose(12), selected),
            Item("1オクターブ下げる", K("Sequencer.OctaveDown", "Shift+↓"), () => roll.Transpose(-12), selected),
        };
    }

    private static PianoRollMenuItem Item(string header, string? gesture, Action click, bool enabled) =>
        new(header, gesture, click, Array.Empty<PianoRollMenuItem>(), enabled);
}
