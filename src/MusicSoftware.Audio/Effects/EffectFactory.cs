using MusicSoftware.Audio.Effects.Guitar;

namespace MusicSoftware.Audio.Effects;

/// <summary>追加できるエフェクトの種類。</summary>
/// <param name="TypeId">種類のID</param>
/// <param name="Name">表示名</param>
public sealed record EffectTypeInfo(string TypeId, string Name);

/// <summary>種類のIDからエフェクトを作る。</summary>
public static class EffectFactory
{
    private static readonly (string Id, string Name, Func<IEffect> Create)[] Entries =
    {
        (ReverbEffect.Id, "リバーブ", () => new ReverbEffect()),
        (DelayEffect.Id, "ディレイ", () => new DelayEffect()),
        (ChorusEffect.Id, "コーラス", () => new ChorusEffect()),
        (DistortionEffect.Id, "ディストーション", () => new DistortionEffect()),
        (CompressorEffect.Id, "コンプレッサー", () => new CompressorEffect()),
        (NoiseGateEffect.Id, "ノイズゲート", () => new NoiseGateEffect()),
        (EqEffect.Id, "EQ", () => new EqEffect()),
        (FilterEffect.Id, "フィルター", () => new FilterEffect()),
        (SaturationEffect.Id, "サチュレーション", () => new SaturationEffect()),
        (FlangerEffect.Id, "フランジャー", () => new FlangerEffect()),
        (PhaserEffect.Id, "フェイザー", () => new PhaserEffect()),
        (TremoloEffect.Id, "トレモロ", () => new TremoloEffect()),
        (PitchCorrectionEffect.Id, "自動ピッチ補正", () => new PitchCorrectionEffect()),
        (AmpEffect.GuitarId, "ギターアンプ", () => new AmpEffect(bass: false)),
        (AmpEffect.BassId, "ベースアンプ", () => new AmpEffect(bass: true)),
        (CabinetEffect.Id, "キャビネット", () => new CabinetEffect()),
        (WahEffect.Id, "ワウ", () => new WahEffect()),
        (PedalboardEffect.Id, "ペダルボード", () => new PedalboardEffect()),
    };

    /// <summary>追加できる種類の一覧（メニューに表示する順）</summary>
    public static IReadOnlyList<EffectTypeInfo> Types { get; } = Entries.Select(e => new EffectTypeInfo(e.Id, e.Name)).ToArray();

    /// <summary>作る。知らない種類なら null。</summary>
    public static IEffect? TryCreate(string? typeId)
    {
        foreach (var entry in Entries)
        {
            if (entry.Id == typeId)
            {
                return entry.Create();
            }
        }

        return null;
    }

    /// <summary>作る。知らない種類なら例外。</summary>
    public static IEffect Create(string typeId) =>
        TryCreate(typeId) ?? throw new ArgumentException($"知らないエフェクトの種類です: {typeId}", nameof(typeId));
}
