using MusicSoftware.Synth.Engine;

namespace MusicSoftware.Synth.Tests.Engine;

/// <summary>SynthPatch（音色）のテスト。</summary>
public class SynthPatchTests
{
    [Fact]
    public void 複製_元を変えても影響しない()
    {
        var a = new SynthPatch();
        SynthPatch b = a.Clone();
        b.FilterCutoff = 100;
        Assert.Equal(8000, a.FilterCutoff);
    }

    [Fact]
    public void 丸め_範囲外の値を上下限にする()
    {
        var p = new SynthPatch
        {
            Version = 99,
            Osc2Semitone = 100, Osc2Detune = -500, OscMix = 2,
            AmpAttack = 0, AmpDecay = 100, AmpSustain = -1, AmpRelease = 0,
            FilterCutoff = 1, FilterResonance = 5, FilterEnvAmount = -3,
            FilterAttack = 100, FilterDecay = 0, FilterSustain = 2, FilterRelease = 100,
            LfoRate = 100, LfoDepth = -1, Portamento = 10, PitchBendRange = 0, MasterVolume = 3,
            ArpTempo = 1, ArpStepsPerBeat = 9, ArpOctaves = 0, ArpGate = 0,
        }.Normalize();

        Assert.Equal(SynthPatch.CurrentVersion, p.Version);
        Assert.Equal(24, p.Osc2Semitone);
        Assert.Equal(-100, p.Osc2Detune);
        Assert.Equal(1, p.OscMix);
        Assert.Equal(AdsrEnvelope.MinSeconds, p.AmpAttack);
        Assert.Equal(SynthPatch.MaxSeconds, p.AmpDecay);
        Assert.Equal(0, p.AmpSustain);
        Assert.Equal(20, p.FilterCutoff);
        Assert.Equal(1, p.FilterResonance);
        Assert.Equal(-1, p.FilterEnvAmount);
        Assert.Equal(1, p.FilterSustain);
        Assert.Equal(20, p.LfoRate);
        Assert.Equal(0, p.LfoDepth);
        Assert.Equal(2, p.Portamento);
        Assert.Equal(1, p.PitchBendRange);
        Assert.Equal(1, p.MasterVolume);
        Assert.Equal(40, p.ArpTempo);
        Assert.Equal(4, p.ArpStepsPerBeat);
        Assert.Equal(1, p.ArpOctaves);
        Assert.Equal(0.1, p.ArpGate);
    }

    [Fact]
    public void 丸め_未定義の列挙値とNaNは既定値()
    {
        var p = new SynthPatch
        {
            Osc1Waveform = (OscWaveform)99, Osc2Waveform = (OscWaveform)99, FilterMode = (FilterMode)99,
            LfoWaveform = (LfoWaveform)99, LfoTarget = (LfoTarget)99, VoiceMode = (VoiceMode)99, ArpMode = (ArpMode)99,
            FilterCutoff = double.NaN, OscMix = double.NaN,
        }.Normalize();
        var d = new SynthPatch();
        Assert.Equal(d.Osc1Waveform, p.Osc1Waveform);
        Assert.Equal(d.Osc2Waveform, p.Osc2Waveform);
        Assert.Equal(d.FilterMode, p.FilterMode);
        Assert.Equal(d.LfoWaveform, p.LfoWaveform);
        Assert.Equal(d.LfoTarget, p.LfoTarget);
        Assert.Equal(d.VoiceMode, p.VoiceMode);
        Assert.Equal(d.ArpMode, p.ArpMode);
        Assert.Equal(d.FilterCutoff, p.FilterCutoff);
        Assert.Equal(d.OscMix, p.OscMix);
    }

    [Fact]
    public void 丸め_範囲内の値はそのまま()
    {
        var p = new SynthPatch { Osc1Waveform = OscWaveform.Noise, FilterCutoff = 440, ArpOctaves = 2 }.Normalize();
        Assert.Equal(OscWaveform.Noise, p.Osc1Waveform);
        Assert.Equal(440, p.FilterCutoff);
        Assert.Equal(2, p.ArpOctaves);
    }
}
