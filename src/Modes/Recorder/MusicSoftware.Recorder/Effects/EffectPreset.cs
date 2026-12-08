using System.Text.Json.Serialization;
using MusicSoftware.Audio.Effects.Guitar;
using MusicSoftware.Recorder.Effects.Plugins;

namespace MusicSoftware.Recorder.Effects;

/// <summary>エフェクト1つ分の保存内容。</summary>
public sealed class EffectState
{
    /// <summary>種類のID</summary>
    public string Type { get; set; } = "";

    /// <summary>有効かどうか</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>パラメーターの値（キー → 値）</summary>
    public Dictionary<string, float> Values { get; set; } = new();

    /// <summary>VST3 プラグインの .vst3 の場所（VST3 のときだけ）</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PluginPath { get; set; }

    /// <summary>VST3 プラグインの種類のID（VST3 のときだけ）</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PluginClassId { get; set; }

    /// <summary>VST3 プラグインの表示名（VST3 のときだけ）</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PluginName { get; set; }

    /// <summary>VST3 プラグインの設定（選んだ音色など。Base64。VST3 のときだけ）</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PluginState { get; set; }

    /// <summary>ペダルボードの系統（A, B の順に、並び順のペダル）。ペダルボード以外は null。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<List<EffectState>>? Branches { get; set; }
}

/// <summary>エフェクトチェーンのプリセット（%APPDATA%\MusicSoftwareP1\presets\effects\名前.json）。</summary>
public sealed class EffectPreset
{
    /// <summary>名前</summary>
    public string Name { get; set; } = "";

    /// <summary>並び順のエフェクト</summary>
    public List<EffectState> Effects { get; set; } = new();
}

/// <summary>エフェクトチェーンと保存内容の変換。</summary>
public static class EffectChainSerializer
{
    /// <summary>今の並びを保存内容にする（VST3 プラグインの設定も取り出すので UI スレッドで呼ぶ）。</summary>
    public static List<EffectState> ToStates(EffectChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        return chain.Effects.Select(ToState).ToList();
    }

    /// <summary>
    /// 保存内容からエフェクトを作る。知らない種類は飛ばし、知らないキーは無視する。
    /// VST3 は host で読み込む（ここではまだ読み込まない。host が null なら使えない環境として作る）。
    /// </summary>
    public static List<IEffect> CreateEffects(IEnumerable<EffectState>? states, IVst3Host? host = null)
    {
        var result = new List<IEffect>();
        foreach (EffectState state in states ?? Enumerable.Empty<EffectState>())
        {
            if (state?.Type == Vst3Effect.Id)
            {
                if (!string.IsNullOrWhiteSpace(state.PluginPath))
                {
                    result.Add(new Vst3Effect(host ?? UnsupportedVst3Host.Instance, state.PluginPath, state.PluginClassId, state.PluginName, DecodeState(state.PluginState))
                    {
                        Enabled = state.Enabled,
                    });
                }

                continue;
            }

            IEffect? effect = EffectFactory.TryCreate(state?.Type);
            if (effect is null)
            {
                continue;
            }

            effect.Enabled = state!.Enabled;
            foreach (EffectParameter p in effect.Parameters)
            {
                if (state.Values is not null && state.Values.TryGetValue(p.Key, out float value))
                {
                    p.Value = value;
                }
            }

            if (effect is PedalboardEffect board && state.Branches is not null)
            {
                int count = Math.Min(board.Branches.Count, state.Branches.Count);
                for (int b = 0; b < count; b++)
                {
                    // ペダルボードの入れ子は ReplaceAll が飛ばす。VST3 はペダルにしない
                    board.Branches[b].ReplaceAll(CreateEffects(state.Branches[b]).Where(e => e is not Vst3Effect));
                }
            }

            result.Add(effect);
        }

        return result;
    }

    private static EffectState ToState(IEffect effect)
    {
        var state = new EffectState
        {
            Type = effect.TypeId,
            Enabled = effect.Enabled,
            Values = effect.Parameters.ToDictionary(p => p.Key, p => p.Value),
            Branches = effect is PedalboardEffect board ? board.Branches.Select(br => br.Pedals.Select(ToState).ToList()).ToList() : null,
        };
        if (effect is Vst3Effect plugin)
        {
            state.PluginPath = plugin.PluginPath;
            state.PluginClassId = plugin.ClassId;
            state.PluginName = plugin.Name;
            byte[]? bytes = plugin.SaveState();
            state.PluginState = bytes is null ? null : Convert.ToBase64String(bytes);
        }

        return state;
    }

    /// <summary>Base64 の設定をバイト列に戻す。空・壊れている場合は null（プラグインの初期設定で使う）。</summary>
    private static byte[]? DecodeState(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>既定の並び（ノイズゲート ON、リバーブ ON、ディレイ OFF。画面遷移図 4.4 の配置例）。</summary>
    public static List<EffectState> DefaultStates() =>
    [
        new EffectState { Type = NoiseGateEffect.Id, Enabled = true },
        new EffectState { Type = ReverbEffect.Id, Enabled = true },
        new EffectState { Type = DelayEffect.Id, Enabled = false },
    ];
}
