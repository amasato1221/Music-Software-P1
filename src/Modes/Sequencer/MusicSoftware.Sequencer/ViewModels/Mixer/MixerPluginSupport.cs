using MusicSoftware.Audio.Effects;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Sequencer.ViewModels.Mixer;

/// <summary>
/// ミキサーで VST3 エフェクトを使うための窓口（探す・画面を開く・設定を取り込む）。
/// エフェクト本体は再生エンジン（<see cref="Engine.SequencePlayer"/>）が持つので、識別子で探してもらう。
/// </summary>
public sealed class MixerPluginSupport
{
    private readonly Func<string, IEffect?> _findEffect;
    private readonly Action<string> _report;

    /// <summary>作成する。</summary>
    /// <param name="host">VST3 ホスト</param>
    /// <param name="findEffect">インサートの識別子から、再生エンジンが作ったエフェクトを探す</param>
    /// <param name="report">ステータスバーへの表示</param>
    public MixerPluginSupport(IVst3Host host, Func<string, IEffect?> findEffect, Action<string> report)
    {
        Host = host ?? throw new ArgumentNullException(nameof(host));
        _findEffect = findEffect ?? throw new ArgumentNullException(nameof(findEffect));
        _report = report ?? throw new ArgumentNullException(nameof(report));
    }

    /// <summary>VST3 ホスト</summary>
    public IVst3Host Host { get; }

    /// <summary>インストール済みの VST3 プラグインを探す（使えない・探せないときは空。探せない理由はステータスバーへ）。</summary>
    public IReadOnlyList<Vst3PluginInfo> Scan()
    {
        if (!Host.IsAvailable)
        {
            return Array.Empty<Vst3PluginInfo>();
        }

        try
        {
            return Host.Scan();
        }
        catch (Exception ex)
        {
            // 探せなくても内蔵エフェクトは選べるようにする
            _report(FailureExplainer.Short("VST3 プラグインを探せませんでした", ex));
            return Array.Empty<Vst3PluginInfo>();
        }
    }

    /// <summary>インサートの VST3 エフェクト（作られていない・VST3 でないなら null）。</summary>
    public Vst3Effect? Find(InsertSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        return slot.Plugin is not null && _findEffect(slot.Id) is Vst3Effect effect && effect.PluginPath == slot.Plugin.Path ? effect : null;
    }

    /// <summary>インサートの VST3 エフェクトの今の設定を、保存する内容へ写す（作られていなければ何もしない）。</summary>
    public void CaptureState(InsertSlot slot)
    {
        if (Find(slot) is { } effect)
        {
            // エフェクトは slot.Plugin から作るので、読み込めていなくても元の設定・種類のIDを持っている
            slot.Plugin!.SetStateBytes(effect.SaveState());
            slot.Plugin.ClassId = effect.ClassId;
        }
    }

    /// <summary>状態の表示（読み込めない理由など。問題がなければ空）。</summary>
    public string StatusOf(InsertSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (!Host.IsAvailable)
        {
            return "この環境では VST3 プラグインを使えません。";
        }

        return Find(slot) switch
        {
            null => "読み込まれていません（再生の準備ができると読み込みます）。",
            { LastError: { } error } => error,
            { IsLoaded: false } => "読み込まれていません。",
            _ => "",
        };
    }

    /// <summary>プラグインの画面を開く。開けないときは理由をステータスバーへ出して false。</summary>
    public bool OpenEditor(InsertSlot slot, string title)
    {
        ArgumentNullException.ThrowIfNull(slot);
        Vst3Effect? effect = Find(slot);
        if (effect?.Instance is not { } instance)
        {
            _report($"画面を開けません：{StatusOf(slot)}");
            return false;
        }

        try
        {
            if (Host.ShowEditor(instance, title))
            {
                return true;
            }

            _report($"{effect.Name} には画面がありません。");
        }
        catch (Exception ex)
        {
            _report(FailureExplainer.Short("画面を開けませんでした", ex));
        }

        return false;
    }
}
