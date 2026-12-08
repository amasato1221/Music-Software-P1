using MusicSoftware.Audio.Effects.Guitar;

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

    /// <summary>ペダルボードの系統（A, B の順に、並び順のペダル）。ペダルボード以外は null。</summary>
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
    /// <summary>今の並びを保存内容にする。</summary>
    public static List<EffectState> ToStates(EffectChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        return ToStates(chain.Effects);
    }

    /// <summary>エフェクトの並びを保存内容にする。ペダルボードは中のペダルも保存する。</summary>
    public static List<EffectState> ToStates(IEnumerable<IEffect> effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return effects.Select(e => new EffectState
        {
            Type = e.TypeId,
            Enabled = e.Enabled,
            Values = e.Parameters.ToDictionary(p => p.Key, p => p.Value),
            Branches = e is PedalboardEffect board ? board.Branches.Select(b => ToStates(b.Pedals)).ToList() : null,
        }).ToList();
    }

    /// <summary>保存内容からエフェクトを作る。知らない種類は飛ばし、知らないキーは無視する。</summary>
    public static List<IEffect> CreateEffects(IEnumerable<EffectState>? states)
    {
        var result = new List<IEffect>();
        foreach (EffectState state in states ?? Enumerable.Empty<EffectState>())
        {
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
                    // ペダルボードの入れ子は ReplaceAll が飛ばす
                    board.Branches[b].ReplaceAll(CreateEffects(state.Branches[b]));
                }
            }

            result.Add(effect);
        }

        return result;
    }

    /// <summary>既定の並び（ノイズゲート ON、リバーブ ON、ディレイ OFF。画面遷移図 4.4 の配置例）。</summary>
    public static List<EffectState> DefaultStates() =>
    [
        new EffectState { Type = NoiseGateEffect.Id, Enabled = true },
        new EffectState { Type = ReverbEffect.Id, Enabled = true },
        new EffectState { Type = DelayEffect.Id, Enabled = false },
    ];
}
