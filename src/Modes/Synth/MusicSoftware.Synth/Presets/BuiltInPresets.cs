using MusicSoftware.Synth.Engine;

namespace MusicSoftware.Synth.Presets;

/// <summary>初期プリセット集（アプリに組み込み。削除・上書きはできない）。</summary>
public static class BuiltInPresets
{
    /// <summary>最初に選ばれるプリセットの名前</summary>
    public const string DefaultName = "初期設定";

    private static readonly (string Name, Func<SynthPatch> Create)[] Items =
    {
        (DefaultName, () => new SynthPatch()),
        ("シンセブラス", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Saw, Osc2Detune = 10, OscMix = 0.5,
            AmpAttack = 0.05, AmpDecay = 0.3, AmpSustain = 0.7, AmpRelease = 0.25,
            FilterCutoff = 600, FilterResonance = 0.25, FilterEnvAmount = 0.6,
            FilterAttack = 0.08, FilterDecay = 0.4, FilterSustain = 0.3, FilterRelease = 0.3,
        }),
        ("ストリングス", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Saw, Osc2Detune = 14, OscMix = 0.5,
            AmpAttack = 0.6, AmpDecay = 0.5, AmpSustain = 0.9, AmpRelease = 1.2,
            FilterCutoff = 3500, FilterResonance = 0.1,
            LfoWaveform = LfoWaveform.Sine, LfoRate = 5.5, LfoTarget = LfoTarget.Pitch, LfoDepth = 0.08,
        }),
        ("シンセベース", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Square, Osc2Semitone = -12, Osc2Detune = 0, OscMix = 0.4,
            AmpAttack = 0.002, AmpDecay = 0.25, AmpSustain = 0.6, AmpRelease = 0.08,
            FilterCutoff = 350, FilterResonance = 0.45, FilterEnvAmount = 0.5,
            FilterAttack = 0.002, FilterDecay = 0.2, FilterSustain = 0.1, FilterRelease = 0.1,
            VoiceMode = VoiceMode.Mono, Portamento = 0.04,
        }),
        ("リード", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Square, Osc2Waveform = OscWaveform.Saw, Osc2Detune = 5, OscMix = 0.45,
            AmpAttack = 0.01, AmpDecay = 0.1, AmpSustain = 0.9, AmpRelease = 0.15,
            FilterCutoff = 4000, FilterResonance = 0.3,
            LfoWaveform = LfoWaveform.Sine, LfoRate = 6, LfoTarget = LfoTarget.Pitch, LfoDepth = 0.15,
            VoiceMode = VoiceMode.Legato, Portamento = 0.08,
        }),
        ("パッド", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Triangle, Osc2Waveform = OscWaveform.Saw, Osc2Detune = 12, OscMix = 0.4,
            AmpAttack = 1.2, AmpDecay = 1.0, AmpSustain = 0.8, AmpRelease = 2.0,
            FilterCutoff = 1500, FilterResonance = 0.2,
            LfoWaveform = LfoWaveform.Triangle, LfoRate = 0.3, LfoTarget = LfoTarget.Filter, LfoDepth = 0.3,
        }),
        ("ベル", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Sine, Osc2Waveform = OscWaveform.Sine, Osc2Semitone = 19, Osc2Detune = 0, OscMix = 0.35,
            AmpAttack = 0.002, AmpDecay = 1.5, AmpSustain = 0, AmpRelease = 1.5,
            FilterCutoff = 12000, FilterResonance = 0,
        }),
        ("オルガン", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Sine, Osc2Waveform = OscWaveform.Sine, Osc2Semitone = 12, Osc2Detune = 0, OscMix = 0.4,
            AmpAttack = 0.005, AmpDecay = 0.05, AmpSustain = 1, AmpRelease = 0.05,
            FilterCutoff = 9000, FilterResonance = 0,
            LfoWaveform = LfoWaveform.Sine, LfoRate = 6.5, LfoTarget = LfoTarget.Volume, LfoDepth = 0.2,
        }),
        ("プラック", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Triangle, Osc2Detune = 3, OscMix = 0.3,
            AmpAttack = 0.001, AmpDecay = 0.35, AmpSustain = 0, AmpRelease = 0.3,
            FilterCutoff = 400, FilterResonance = 0.35, FilterEnvAmount = 0.7,
            FilterAttack = 0.001, FilterDecay = 0.2, FilterSustain = 0, FilterRelease = 0.2,
        }),
        ("アルペジオ", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Square, Osc2Waveform = OscWaveform.Saw, Osc2Semitone = 12, Osc2Detune = 4, OscMix = 0.35,
            AmpAttack = 0.002, AmpDecay = 0.2, AmpSustain = 0.3, AmpRelease = 0.15,
            FilterCutoff = 1200, FilterResonance = 0.4, FilterEnvAmount = 0.4,
            FilterAttack = 0.001, FilterDecay = 0.15, FilterSustain = 0.2, FilterRelease = 0.15,
            ArpEnabled = true, ArpMode = ArpMode.UpDown, ArpTempo = 128, ArpStepsPerBeat = 4, ArpOctaves = 2, ArpGate = 0.6,
        }),
        ("ノイズ効果音", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Noise, Osc2Waveform = OscWaveform.Noise, OscMix = 0.5,
            AmpAttack = 0.3, AmpDecay = 1.0, AmpSustain = 0.4, AmpRelease = 1.0,
            FilterMode = FilterMode.BandPass, FilterCutoff = 1500, FilterResonance = 0.6,
            LfoWaveform = LfoWaveform.Saw, LfoRate = 0.5, LfoTarget = LfoTarget.Filter, LfoDepth = 0.6,
        }),

        // ---- 2026-12-15 追加（Issue #176：ベース・リード・パッド・鍵盤・効果音を3個ずつ） ----
        ("サブベース", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Sine, Osc2Waveform = OscWaveform.Triangle, Osc2Semitone = 12, Osc2Detune = 0, OscMix = 0.2,
            AmpAttack = 0.003, AmpDecay = 0.4, AmpSustain = 0.85, AmpRelease = 0.1,
            FilterCutoff = 900, FilterResonance = 0,
            VoiceMode = VoiceMode.Mono, Portamento = 0.02,
        }),
        ("アシッドベース", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Saw, Osc2Detune = 0, OscMix = 0,
            AmpAttack = 0.002, AmpDecay = 0.2, AmpSustain = 0.7, AmpRelease = 0.06,
            FilterCutoff = 300, FilterResonance = 0.75, FilterEnvAmount = 0.8,
            FilterAttack = 0.001, FilterDecay = 0.18, FilterSustain = 0.05, FilterRelease = 0.08,
            VoiceMode = VoiceMode.Legato, Portamento = 0.06,
        }),
        ("ワブルベース", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Square, Osc2Semitone = -12, Osc2Detune = 3, OscMix = 0.5,
            AmpAttack = 0.005, AmpDecay = 0.3, AmpSustain = 0.9, AmpRelease = 0.1,
            FilterCutoff = 700, FilterResonance = 0.5,
            LfoWaveform = LfoWaveform.Sine, LfoRate = 4, LfoTarget = LfoTarget.Filter, LfoDepth = 0.8,
            VoiceMode = VoiceMode.Mono,
        }),
        ("スクエアリード", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Square, Osc2Waveform = OscWaveform.Square, Osc2Semitone = 12, Osc2Detune = 3, OscMix = 0.25,
            AmpAttack = 0.005, AmpDecay = 0.1, AmpSustain = 0.85, AmpRelease = 0.12,
            FilterCutoff = 5000, FilterResonance = 0.15,
            LfoWaveform = LfoWaveform.Sine, LfoRate = 5.5, LfoTarget = LfoTarget.Pitch, LfoDepth = 0.1,
            VoiceMode = VoiceMode.Mono, Portamento = 0.03,
        }),
        ("ソフトリード", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Triangle, Osc2Waveform = OscWaveform.Sine, Osc2Semitone = 12, Osc2Detune = 0, OscMix = 0.3,
            AmpAttack = 0.04, AmpDecay = 0.2, AmpSustain = 0.8, AmpRelease = 0.3,
            FilterCutoff = 3000, FilterResonance = 0.1,
            LfoWaveform = LfoWaveform.Sine, LfoRate = 5, LfoTarget = LfoTarget.Pitch, LfoDepth = 0.12,
            VoiceMode = VoiceMode.Legato, Portamento = 0.1,
        }),
        ("厚いリード", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Saw, Osc2Detune = 18, OscMix = 0.5,
            AmpAttack = 0.01, AmpDecay = 0.2, AmpSustain = 0.9, AmpRelease = 0.25,
            FilterCutoff = 6000, FilterResonance = 0.2,
        }),
        ("暖かいパッド", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Triangle, Osc2Detune = 9, OscMix = 0.5,
            AmpAttack = 0.8, AmpDecay = 1.0, AmpSustain = 0.85, AmpRelease = 1.6,
            FilterCutoff = 900, FilterResonance = 0.1, FilterEnvAmount = 0.2,
            FilterAttack = 1.0, FilterDecay = 1.5, FilterSustain = 0.6, FilterRelease = 1.5,
        }),
        ("暗いパッド", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Square, Osc2Waveform = OscWaveform.Saw, Osc2Semitone = -12, Osc2Detune = 6, OscMix = 0.5,
            AmpAttack = 1.5, AmpDecay = 1.5, AmpSustain = 0.8, AmpRelease = 2.5,
            FilterCutoff = 500, FilterResonance = 0.3,
            LfoWaveform = LfoWaveform.Sine, LfoRate = 0.2, LfoTarget = LfoTarget.Filter, LfoDepth = 0.25,
        }),
        ("きらめくパッド", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Sine, Osc2Semitone = 12, Osc2Detune = 8, OscMix = 0.45,
            AmpAttack = 0.5, AmpDecay = 1.0, AmpSustain = 0.75, AmpRelease = 2.0,
            FilterMode = FilterMode.HighPass, FilterCutoff = 400, FilterResonance = 0.2,
            LfoWaveform = LfoWaveform.Triangle, LfoRate = 3, LfoTarget = LfoTarget.Volume, LfoDepth = 0.2,
        }),
        ("エレピ", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Sine, Osc2Waveform = OscWaveform.Sine, Osc2Semitone = 12, Osc2Detune = 2, OscMix = 0.25,
            AmpAttack = 0.002, AmpDecay = 1.2, AmpSustain = 0.2, AmpRelease = 0.4,
            FilterCutoff = 5000, FilterResonance = 0,
            LfoWaveform = LfoWaveform.Sine, LfoRate = 4.5, LfoTarget = LfoTarget.Volume, LfoDepth = 0.15,
        }),
        ("クラビ", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Square, Osc2Waveform = OscWaveform.Saw, Osc2Detune = 2, OscMix = 0.4,
            AmpAttack = 0.001, AmpDecay = 0.3, AmpSustain = 0.1, AmpRelease = 0.08,
            FilterMode = FilterMode.BandPass, FilterCutoff = 1800, FilterResonance = 0.4, FilterEnvAmount = 0.4,
            FilterAttack = 0.001, FilterDecay = 0.15, FilterSustain = 0.2, FilterRelease = 0.08,
        }),
        ("ピコピコ鍵盤", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Square, Osc2Waveform = OscWaveform.Square, Osc2Semitone = 12, Osc2Detune = 0, OscMix = 0.2,
            AmpAttack = 0.001, AmpDecay = 0.15, AmpSustain = 0.5, AmpRelease = 0.05,
            FilterCutoff = 12000, FilterResonance = 0,
        }),
        ("サイレン", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Saw, Osc2Waveform = OscWaveform.Square, Osc2Detune = 5, OscMix = 0.5,
            AmpAttack = 0.1, AmpDecay = 0.5, AmpSustain = 0.9, AmpRelease = 0.5,
            FilterCutoff = 3000, FilterResonance = 0.3,
            LfoWaveform = LfoWaveform.Triangle, LfoRate = 0.8, LfoTarget = LfoTarget.Pitch, LfoDepth = 0.9,
        }),
        ("レーザー", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Square, Osc2Waveform = OscWaveform.Saw, Osc2Semitone = 7, Osc2Detune = 0, OscMix = 0.3,
            AmpAttack = 0.001, AmpDecay = 0.25, AmpSustain = 0, AmpRelease = 0.1,
            FilterCutoff = 8000, FilterResonance = 0.5,
            LfoWaveform = LfoWaveform.Saw, LfoRate = 12, LfoTarget = LfoTarget.Pitch, LfoDepth = 1,
        }),
        ("風の音", () => new SynthPatch
        {
            Osc1Waveform = OscWaveform.Noise, Osc2Waveform = OscWaveform.Noise, OscMix = 0.5,
            AmpAttack = 1.0, AmpDecay = 1.5, AmpSustain = 0.7, AmpRelease = 2.0,
            FilterMode = FilterMode.BandPass, FilterCutoff = 800, FilterResonance = 0.7,
            LfoWaveform = LfoWaveform.Random, LfoRate = 0.7, LfoTarget = LfoTarget.Filter, LfoDepth = 0.7,
        }),
    };

    /// <summary>初期プリセットの名前の一覧</summary>
    public static IReadOnlyList<string> Names { get; } = Items.Select(i => i.Name).ToArray();

    /// <summary>初期プリセットの名前かどうか。</summary>
    public static bool Contains(string name) => Names.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>初期プリセットを作る（毎回新しいインスタンス）。ない場合は null。</summary>
    public static SynthPatch? Create(string name)
    {
        foreach ((string itemName, Func<SynthPatch> create) in Items)
        {
            if (string.Equals(itemName, name, StringComparison.OrdinalIgnoreCase))
            {
                return create().Normalize();
            }
        }

        return null;
    }
}
