namespace MusicSoftware.Synth.Engine;

/// <summary>
/// 音色（パッチ）。プリセットとして JSON で保存する。
/// 値の範囲は <see cref="Normalize"/> で丸める。
/// </summary>
public sealed class SynthPatch
{
    /// <summary>現在の形式の版数（2＝ユニゾン・エフェクトを追加。版1のファイルは足りない項目を既定値で読む）</summary>
    public const int CurrentVersion = 2;

    /// <summary>ユニゾンの最大の重ね数</summary>
    public const int MaxUnisonVoices = 8;

    /// <summary>時間（秒）の最大値</summary>
    public const double MaxSeconds = 10;

    /// <summary>形式の版数</summary>
    public int Version { get; set; } = CurrentVersion;

    // ---- オシレーター ----

    /// <summary>オシレーター1の波形</summary>
    public OscWaveform Osc1Waveform { get; set; } = OscWaveform.Saw;

    /// <summary>オシレーター2の波形</summary>
    public OscWaveform Osc2Waveform { get; set; } = OscWaveform.Square;

    /// <summary>オシレーター2の音程（半音、-24～24）</summary>
    public int Osc2Semitone { get; set; }

    /// <summary>オシレーター2のデチューン（セント、-100～100）</summary>
    public double Osc2Detune { get; set; } = 7;

    /// <summary>ミックス（0＝オシレーター1だけ、1＝オシレーター2だけ）</summary>
    public double OscMix { get; set; } = 0.5;

    // ---- ユニゾン ----

    /// <summary>ユニゾンの重ね数（1～8。1 は重ねない）</summary>
    public int UnisonVoices { get; set; } = 1;

    /// <summary>ユニゾンのデチューン（いちばん外側の音のずれ、セント、0～100）</summary>
    public double UnisonDetune { get; set; } = 20;

    /// <summary>ユニゾンの左右の広がり（0＝中央だけ、1＝左右いっぱい）</summary>
    public double UnisonSpread { get; set; } = 0.5;

    // ---- 音量エンベロープ ----

    /// <summary>音量のアタック（秒）</summary>
    public double AmpAttack { get; set; } = 0.01;

    /// <summary>音量のディケイ（秒）</summary>
    public double AmpDecay { get; set; } = 0.2;

    /// <summary>音量のサステイン（0～1）</summary>
    public double AmpSustain { get; set; } = 0.8;

    /// <summary>音量のリリース（秒）</summary>
    public double AmpRelease { get; set; } = 0.3;

    // ---- フィルター ----

    /// <summary>フィルターの種類</summary>
    public FilterMode FilterMode { get; set; } = FilterMode.LowPass;

    /// <summary>カットオフ (Hz、20～20000)</summary>
    public double FilterCutoff { get; set; } = 8000;

    /// <summary>レゾナンス（0～1）</summary>
    public double FilterResonance { get; set; } = 0.2;

    /// <summary>フィルターエンベロープのかかり具合（-1～1。1 で 5 オクターブ上まで動く）</summary>
    public double FilterEnvAmount { get; set; }

    /// <summary>フィルターのアタック（秒）</summary>
    public double FilterAttack { get; set; } = 0.01;

    /// <summary>フィルターのディケイ（秒）</summary>
    public double FilterDecay { get; set; } = 0.3;

    /// <summary>フィルターのサステイン（0～1）</summary>
    public double FilterSustain { get; set; } = 0.5;

    /// <summary>フィルターのリリース（秒）</summary>
    public double FilterRelease { get; set; } = 0.3;

    // ---- LFO ----

    /// <summary>LFO の波形</summary>
    public LfoWaveform LfoWaveform { get; set; } = LfoWaveform.Sine;

    /// <summary>LFO の速さ (Hz、0.05～20)</summary>
    public double LfoRate { get; set; } = 5;

    /// <summary>LFO の適用先</summary>
    public LfoTarget LfoTarget { get; set; } = LfoTarget.Pitch;

    /// <summary>LFO の深さ（0～1）</summary>
    public double LfoDepth { get; set; }

    // ---- 発音 ----

    /// <summary>発音の方式</summary>
    public VoiceMode VoiceMode { get; set; } = VoiceMode.Poly;

    /// <summary>ポルタメント（音程が移る時間、秒、0～2。モノ・レガートで有効）</summary>
    public double Portamento { get; set; }

    /// <summary>ピッチベンドの幅（半音、1～12）</summary>
    public int PitchBendRange { get; set; } = 2;

    /// <summary>マスター音量（0～1）</summary>
    public double MasterVolume { get; set; } = 0.7;

    // ---- アルペジエーター ----

    /// <summary>アルペジエーターを使うか</summary>
    public bool ArpEnabled { get; set; }

    /// <summary>アルペジエーターの並び順</summary>
    public ArpMode ArpMode { get; set; } = ArpMode.Up;

    /// <summary>テンポ（BPM、40～300）</summary>
    public double ArpTempo { get; set; } = 120;

    /// <summary>1拍あたりの音の数（1＝4分音符、2＝8分、3＝3連符、4＝16分）</summary>
    public int ArpStepsPerBeat { get; set; } = 4;

    /// <summary>オクターブの範囲（1～3）</summary>
    public int ArpOctaves { get; set; } = 1;

    /// <summary>ゲート（1音の長さの割合、0.1～1）</summary>
    public double ArpGate { get; set; } = 0.5;

    // ---- エフェクト（コーラス → ディレイ → リバーブの順にかける。値の意味は MusicSoftware.Audio.Effects と同じ） ----

    /// <summary>コーラスを使うか</summary>
    public bool ChorusEnabled { get; set; }

    /// <summary>コーラスの速さ (Hz、0.1～5)</summary>
    public double ChorusRate { get; set; } = 1;

    /// <summary>コーラスの深さ (ms、0～10)</summary>
    public double ChorusDepth { get; set; } = 3;

    /// <summary>コーラスのミックス（%、0～100）</summary>
    public double ChorusMix { get; set; } = 50;

    /// <summary>ディレイを使うか</summary>
    public bool DelayEnabled { get; set; }

    /// <summary>ディレイの時間 (ms、1～2000)</summary>
    public double DelayTime { get; set; } = 350;

    /// <summary>ディレイのフィードバック（%、0～95）</summary>
    public double DelayFeedback { get; set; } = 35;

    /// <summary>ディレイのミックス（%、0～100）</summary>
    public double DelayMix { get; set; } = 30;

    /// <summary>リバーブを使うか</summary>
    public bool ReverbEnabled { get; set; }

    /// <summary>リバーブの部屋の大きさ（%、0～100）</summary>
    public double ReverbSize { get; set; } = 50;

    /// <summary>リバーブの残響時間（秒、0.1～10）</summary>
    public double ReverbDecay { get; set; } = 1.5;

    /// <summary>リバーブのミックス（%、0～100）</summary>
    public double ReverbMix { get; set; } = 25;

    /// <summary>複製を作る。</summary>
    public SynthPatch Clone() => (SynthPatch)MemberwiseClone();

    /// <summary>範囲外の値を丸め、未定義の列挙値を既定値に戻す。</summary>
    /// <returns>自分自身</returns>
    public SynthPatch Normalize()
    {
        var d = new SynthPatch();
        Version = CurrentVersion;
        Osc1Waveform = Enum.IsDefined(Osc1Waveform) ? Osc1Waveform : d.Osc1Waveform;
        Osc2Waveform = Enum.IsDefined(Osc2Waveform) ? Osc2Waveform : d.Osc2Waveform;
        Osc2Semitone = Math.Clamp(Osc2Semitone, -24, 24);
        Osc2Detune = Clamp(Osc2Detune, -100, 100, d.Osc2Detune);
        OscMix = Clamp(OscMix, 0, 1, d.OscMix);
        UnisonVoices = Math.Clamp(UnisonVoices, 1, MaxUnisonVoices);
        UnisonDetune = Clamp(UnisonDetune, 0, 100, d.UnisonDetune);
        UnisonSpread = Clamp(UnisonSpread, 0, 1, d.UnisonSpread);
        AmpAttack = Clamp(AmpAttack, AdsrEnvelope.MinSeconds, MaxSeconds, d.AmpAttack);
        AmpDecay = Clamp(AmpDecay, AdsrEnvelope.MinSeconds, MaxSeconds, d.AmpDecay);
        AmpSustain = Clamp(AmpSustain, 0, 1, d.AmpSustain);
        AmpRelease = Clamp(AmpRelease, AdsrEnvelope.MinSeconds, MaxSeconds, d.AmpRelease);
        FilterMode = Enum.IsDefined(FilterMode) ? FilterMode : d.FilterMode;
        FilterCutoff = Clamp(FilterCutoff, 20, 20000, d.FilterCutoff);
        FilterResonance = Clamp(FilterResonance, 0, 1, d.FilterResonance);
        FilterEnvAmount = Clamp(FilterEnvAmount, -1, 1, d.FilterEnvAmount);
        FilterAttack = Clamp(FilterAttack, AdsrEnvelope.MinSeconds, MaxSeconds, d.FilterAttack);
        FilterDecay = Clamp(FilterDecay, AdsrEnvelope.MinSeconds, MaxSeconds, d.FilterDecay);
        FilterSustain = Clamp(FilterSustain, 0, 1, d.FilterSustain);
        FilterRelease = Clamp(FilterRelease, AdsrEnvelope.MinSeconds, MaxSeconds, d.FilterRelease);
        LfoWaveform = Enum.IsDefined(LfoWaveform) ? LfoWaveform : d.LfoWaveform;
        LfoRate = Clamp(LfoRate, 0.05, 20, d.LfoRate);
        LfoTarget = Enum.IsDefined(LfoTarget) ? LfoTarget : d.LfoTarget;
        LfoDepth = Clamp(LfoDepth, 0, 1, d.LfoDepth);
        VoiceMode = Enum.IsDefined(VoiceMode) ? VoiceMode : d.VoiceMode;
        Portamento = Clamp(Portamento, 0, 2, d.Portamento);
        PitchBendRange = Math.Clamp(PitchBendRange, 1, 12);
        MasterVolume = Clamp(MasterVolume, 0, 1, d.MasterVolume);
        ArpMode = Enum.IsDefined(ArpMode) ? ArpMode : d.ArpMode;
        ArpTempo = Clamp(ArpTempo, 40, 300, d.ArpTempo);
        ArpStepsPerBeat = Math.Clamp(ArpStepsPerBeat, 1, 4);
        ArpOctaves = Math.Clamp(ArpOctaves, 1, 3);
        ArpGate = Clamp(ArpGate, 0.1, 1, d.ArpGate);
        ChorusRate = Clamp(ChorusRate, 0.1, 5, d.ChorusRate);
        ChorusDepth = Clamp(ChorusDepth, 0, 10, d.ChorusDepth);
        ChorusMix = Clamp(ChorusMix, 0, 100, d.ChorusMix);
        DelayTime = Clamp(DelayTime, 1, 2000, d.DelayTime);
        DelayFeedback = Clamp(DelayFeedback, 0, 95, d.DelayFeedback);
        DelayMix = Clamp(DelayMix, 0, 100, d.DelayMix);
        ReverbSize = Clamp(ReverbSize, 0, 100, d.ReverbSize);
        ReverbDecay = Clamp(ReverbDecay, 0.1, 10, d.ReverbDecay);
        ReverbMix = Clamp(ReverbMix, 0, 100, d.ReverbMix);
        return this;
    }

    /// <summary>範囲に丸める。NaN（数でない値）は既定値にする。</summary>
    internal static double Clamp(double value, double min, double max, double fallback) =>
        double.IsNaN(value) ? fallback : Math.Clamp(value, min, max);
}
