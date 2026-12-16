using MusicSoftware.Core.Platform;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// ミキサーの「＋エフェクト」のメニュー。Avalonia 版は VST3 を扱わない（Mac では使えない。Windows での扱いは段階5で決める）ので、
/// 内蔵エフェクトの種類を並べ、VST3 が使えないときは最後に押せない項目で理由を示す（Issue #124）。
/// </summary>
public static class MixerInsertMenu
{
    /// <summary>使えるエフェクトがないときの項目</summary>
    public const string EmptyHeader = "（使えるエフェクトがありません）";

    /// <summary>メニューの項目を作る。選ぶとその帯にエフェクトを加える。</summary>
    public static IReadOnlyList<MenuEntry> Build(MixerViewModel mixer, MixerStripViewModel strip)
    {
        ArgumentNullException.ThrowIfNull(mixer);
        ArgumentNullException.ThrowIfNull(strip);
        var entries = new List<MenuEntry>();
        foreach (var type in mixer.EffectTypes)
        {
            string id = type.TypeId;
            entries.Add(MenuEntry.Item(type.Name, () => strip.AddInsertCommand.Execute(id)));
        }

        if (entries.Count == 0)
        {
            entries.Add(new MenuEntry(EmptyHeader, null, Array.Empty<MenuEntry>(), IsEnabled: false));
        }

        if (!mixer.IsVst3Available)
        {
            entries.Add(MenuEntry.Separator);
            entries.Add(new MenuEntry(PlatformLimitNotice.Vst3MenuHeader, null, Array.Empty<MenuEntry>(), IsEnabled: false));
        }

        return entries;
    }
}
