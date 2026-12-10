using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>メニューの1項目（画面の部品にする前の形。単体テスト用に分けている）。</summary>
/// <param name="Header">表示する文字（区切り線なら空）</param>
/// <param name="Click">選んだときの処理（子を持つ項目・区切り線は null）</param>
/// <param name="Children">子の項目</param>
/// <param name="IsEnabled">選べるか</param>
/// <param name="IsSeparator">区切り線か</param>
public sealed record MenuEntry(string Header, Action? Click, IReadOnlyList<MenuEntry> Children, bool IsEnabled = true, bool IsSeparator = false)
{
    /// <summary>区切り線</summary>
    public static MenuEntry Separator { get; } = new(string.Empty, null, Array.Empty<MenuEntry>(), IsSeparator: true);

    /// <summary>選ぶと処理をする項目。</summary>
    public static MenuEntry Item(string header, Action click) => new(header, click, Array.Empty<MenuEntry>());

    /// <summary>子を持つ項目。子がなければ選べない。</summary>
    public static MenuEntry Group(string header, IReadOnlyList<MenuEntry> children) =>
        new(header, null, children, IsEnabled: children.Count > 0);
}

/// <summary>ステップ入力の「＋ 行を追加」のメニュー（WPF 版と同じ並び）。</summary>
public static class StepRowMenu
{
    /// <summary>サンプラーのパッドの数</summary>
    public const int PadCount = 16;

    /// <summary>
    /// メニューを作る：内蔵ドラムのキットごとの音 → 区切り → WAV ファイルから… → 取り込んだ音から → サンプラーのキットから。
    /// 取り込んだ音・サンプラーのキットがないときは、その項目を選べなくする。
    /// </summary>
    public static IReadOnlyList<MenuEntry> Build(SequencerViewModel vm)
    {
        ArgumentNullException.ThrowIfNull(vm);
        var entries = new List<MenuEntry>();
        foreach (DrumKitInfo kit in DrumLibrary.Kits)
        {
            string preset = DrumLibrary.KitPrefix + kit.Name;
            entries.Add(MenuEntry.Group(
                $"内蔵ドラム（{kit.Name}）",
                DrumMap.Sounds.Select(sound => MenuEntry.Item(sound.Name, () => vm.AddDrumRow(preset, sound))).ToList()));
        }

        entries.Add(MenuEntry.Separator);
        entries.Add(MenuEntry.Item("WAV ファイルから…", () => vm.AddSoundFileRows()));
        entries.Add(MenuEntry.Group(
            "取り込んだ音から",
            vm.Drums.ListUserSounds().Select(file => MenuEntry.Item(file, () => vm.AddImportedSoundRow(file))).ToList()));
        entries.Add(MenuEntry.Group(
            "サンプラーのキットから",
            vm.GetSamplerPadPresets().Select(preset => MenuEntry.Group(
                preset,
                Enumerable.Range(0, PadCount).Select(pad => MenuEntry.Item($"パッド {pad + 1}", () => vm.AddSamplerPadRow(preset, pad))).ToList())).ToList()));
        return entries;
    }
}
