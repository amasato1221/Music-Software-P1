using MusicSoftware.Audio.Effects.Guitar;

namespace MusicSoftware.Recorder.Effects;

/// <summary>
/// 最初から入っているプリセット（ギター・ベース用）。ファイルには保存せず、一覧の先頭に「［内蔵］」付きで出す。
/// 上書き・削除はできない。
/// </summary>
public static class BuiltInPresets
{
    /// <summary>内蔵プリセットの名前の頭につける文字</summary>
    public const string Prefix = "［内蔵］";

    private static readonly EffectPreset[] All =
    [
        Preset("ギター クリーン",
            Effect(NoiseGateEffect.Id),
            Board(0, 50, [Effect(CompressorEffect.Id), Effect(ChorusEffect.Id)], [Effect(DelayEffect.Id, enabled: false)]),
            Effect(AmpEffect.GuitarId, ("model", 0), ("gain", 4), ("treble", 6)),
            Effect(CabinetEffect.Id, ("cabinet", 1), ("mic", 1)),
            Effect(ReverbEffect.Id)),
        Preset("ギター クランチ",
            Effect(NoiseGateEffect.Id),
            Board(0, 50, [Effect(WahEffect.Id, enabled: false), Effect(DistortionEffect.Id, ("drive", 10), ("output", -6))], []),
            Effect(AmpEffect.GuitarId, ("model", 1), ("gain", 6), ("mid", 6)),
            Effect(CabinetEffect.Id, ("cabinet", 2), ("mic", 0)),
            Effect(ReverbEffect.Id, ("mix", 20))),
        Preset("ギター ハイゲイン",
            Effect(NoiseGateEffect.Id, ("threshold", -50)),
            Effect(AmpEffect.GuitarId, ("model", 2), ("gain", 7), ("bass", 6), ("mid", 4), ("treble", 6)),
            Effect(CabinetEffect.Id, ("cabinet", 2), ("mic", 0), ("position", 20)),
            Effect(DelayEffect.Id, enabled: false)),
        Preset("ギター デュアル（コーラスとディレイ）",
            Board(1, 50, [Effect(ChorusEffect.Id, ("mix", 100))], [Effect(DelayEffect.Id, ("mix", 100))]),
            Effect(AmpEffect.GuitarId, ("model", 0), ("gain", 4)),
            Effect(CabinetEffect.Id, ("cabinet", 1), ("mic", 1)),
            Effect(ReverbEffect.Id, ("mix", 20))),
        Preset("ベース クリーン",
            Effect(CompressorEffect.Id),
            Effect(AmpEffect.BassId, ("model", 0), ("gain", 4), ("bass", 6)),
            Effect(CabinetEffect.Id, ("cabinet", 3), ("mic", 0))),
        Preset("ベース ドライブ",
            Effect(CompressorEffect.Id),
            Effect(AmpEffect.BassId, ("model", 1), ("gain", 6), ("mid", 6)),
            Effect(CabinetEffect.Id, ("cabinet", 4), ("mic", 0))),
    ];

    /// <summary>一覧に出す名前（「［内蔵］」付き、表示順）</summary>
    public static IReadOnlyList<string> Names { get; } = All.Select(p => Prefix + p.Name).ToArray();

    /// <summary>内蔵プリセットの名前（「［内蔵］」で始まる）かどうか。</summary>
    public static bool IsBuiltIn(string? name) => name is not null && name.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>内蔵プリセットを返す（呼ぶたびに新しく作る）。ない場合は null。</summary>
    public static EffectPreset? Find(string? name)
    {
        if (!IsBuiltIn(name))
        {
            return null;
        }

        string bare = name![Prefix.Length..];
        EffectPreset? found = All.FirstOrDefault(p => p.Name == bare);
        return found is null ? null : new EffectPreset { Name = name, Effects = Clone(found.Effects) };
    }

    private static List<EffectState> Clone(List<EffectState> states) => states.Select(s => new EffectState
    {
        Type = s.Type,
        Enabled = s.Enabled,
        Values = new Dictionary<string, float>(s.Values),
        Branches = s.Branches?.Select(Clone).ToList(),
    }).ToList();

    private static EffectPreset Preset(string name, params EffectState[] effects) => new() { Name = name, Effects = [.. effects] };

    private static EffectState Effect(string type, params (string Key, float Value)[] values) => Effect(type, true, values);

    private static EffectState Effect(string type, bool enabled, params (string Key, float Value)[] values) => new()
    {
        Type = type,
        Enabled = enabled,
        Values = values.ToDictionary(v => v.Key, v => v.Value),
    };

    private static EffectState Board(int mode, float balance, EffectState[] a, EffectState[] b) => new()
    {
        Type = PedalboardEffect.Id,
        Values = new Dictionary<string, float> { ["mode"] = mode, ["balance"] = balance },
        Branches = [[.. a], [.. b]],
    };
}
