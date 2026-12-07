using MusicSoftware.Audio.Music;

namespace MusicSoftware.Synth.Engine;

/// <summary>音を揺らす量など、全ボイス共通の変化量（1サンプル分）。</summary>
/// <param name="PitchSemitones">音程のずれ（半音。ピッチベンド＋LFO）</param>
/// <param name="FilterOctaves">カットオフのずれ（オクターブ。LFO）</param>
/// <param name="AmpScale">音量の倍率（LFO のトレモロ）</param>
internal readonly record struct Modulation(double PitchSemitones, double FilterOctaves, float AmpScale);

/// <summary>
/// ボイス（1音分の発音部）。オシレーター2基 → ミックス → フィルター → アンプ。
/// 音声スレッドだけが触る。
/// </summary>
internal sealed class Voice
{
    /// <summary>周波数・カットオフを計算し直す間隔（サンプル数）</summary>
    internal const int ControlInterval = 16;

    /// <summary>フィルターエンベロープが 1 のときに動くオクターブ数</summary>
    internal const double FilterEnvOctaves = 5;

    /// <summary>1ボイスの音量（16音重ねても割れにくくする）</summary>
    internal const float VoiceGain = 0.25f;

    private readonly Oscillator _osc1;
    private readonly Oscillator _osc2;
    private readonly StateVariableFilter _filter = new();
    private double _currentNote;
    private double _targetNote;
    private double _glideStep;
    private int _controlCounter;
    private double _freq1;
    private double _freq2;

    /// <summary>作成する。</summary>
    /// <param name="index">ボイス番号（ノイズの種を変えるため）</param>
    public Voice(int index)
    {
        _osc1 = new Oscillator((uint)(index * 2 + 1) * 2654435761u);
        _osc2 = new Oscillator((uint)(index * 2 + 2) * 2654435761u);
    }

    /// <summary>音量エンベロープ</summary>
    public AdsrEnvelope AmpEnvelope { get; } = new();

    /// <summary>フィルターエンベロープ</summary>
    public AdsrEnvelope FilterEnvelope { get; } = new();

    /// <summary>鳴らしているノート番号（鳴っていなければ -1）</summary>
    public int Note { get; private set; } = -1;

    /// <summary>ベロシティ（0～1）</summary>
    public float Velocity { get; private set; }

    /// <summary>鳴り始めた順番（ボイススティールで最も古いものを選ぶため）</summary>
    public long StartOrder { get; private set; }

    /// <summary>鍵盤が押されたままか</summary>
    public bool IsHeld { get; set; }

    /// <summary>サステインペダルで伸ばしているか</summary>
    public bool IsSustained { get; set; }

    /// <summary>鳴っている（リリース中を含む）か</summary>
    public bool IsActive => AmpEnvelope.IsActive;

    /// <summary>今の音程（ポルタメント中は移動途中の値）</summary>
    public double CurrentPitch => _currentNote;

    /// <summary>
    /// 鳴らし始める。
    /// </summary>
    /// <param name="note">ノート番号</param>
    /// <param name="velocity">ベロシティ（0～1）</param>
    /// <param name="order">鳴り始めた順番</param>
    /// <param name="glideFrom">ポルタメントの開始音程（null なら移動しない）</param>
    /// <param name="retrigger">エンベロープを最初からにするか（レガートでは false）</param>
    /// <param name="patch">音色</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    public void Start(int note, float velocity, long order, double? glideFrom, bool retrigger, SynthPatch patch, int sampleRate)
    {
        bool wasActive = IsActive;
        Note = note;
        Velocity = velocity;
        StartOrder = order;
        IsHeld = true;
        IsSustained = false;
        _targetNote = note;
        if (glideFrom is double from && patch.Portamento > 0)
        {
            _currentNote = from;
            _glideStep = Math.Abs(note - from) / (patch.Portamento * sampleRate);
        }
        else
        {
            _currentNote = note;
            _glideStep = 0;
        }

        ApplyPatch(patch, sampleRate);
        if (retrigger || !wasActive)
        {
            if (!wasActive)
            {
                // 無音から鳴らす場合はフィルターと位相を初期化する
                _filter.Reset();
                _osc1.Reset();
                _osc2.Reset();
            }

            AmpEnvelope.Start();
            FilterEnvelope.Start();
        }

        _controlCounter = 0;
    }

    /// <summary>鍵盤を離した（リリースに入る）。</summary>
    public void Release()
    {
        IsHeld = false;
        IsSustained = false;
        AmpEnvelope.Release();
        FilterEnvelope.Release();
    }

    /// <summary>すぐに止める。</summary>
    public void Kill()
    {
        IsHeld = false;
        IsSustained = false;
        Note = -1;
        AmpEnvelope.Reset();
        FilterEnvelope.Reset();
    }

    /// <summary>音色の変更を反映する（エンベロープ時間・波形・フィルターの種類）。</summary>
    public void ApplyPatch(SynthPatch patch, int sampleRate)
    {
        _osc1.Waveform = patch.Osc1Waveform;
        _osc2.Waveform = patch.Osc2Waveform;
        _filter.Mode = patch.FilterMode;
        AmpEnvelope.Configure(patch.AmpAttack, patch.AmpDecay, patch.AmpSustain, patch.AmpRelease, sampleRate);
        FilterEnvelope.Configure(patch.FilterAttack, patch.FilterDecay, patch.FilterSustain, patch.FilterRelease, sampleRate);
        _controlCounter = 0;
    }

    /// <summary>1サンプル分の音を作る（モノラル）。鳴っていなければ 0。</summary>
    public float Render(SynthPatch patch, in Modulation mod, int sampleRate)
    {
        if (!IsActive)
        {
            return 0;
        }

        // ポルタメント：目標の音程へ少しずつ近づける
        if (_currentNote < _targetNote)
        {
            _currentNote = Math.Min(_targetNote, _currentNote + _glideStep);
        }
        else if (_currentNote > _targetNote)
        {
            _currentNote = Math.Max(_targetNote, _currentNote - _glideStep);
        }

        float filterEnv = FilterEnvelope.Next();
        float ampEnv = AmpEnvelope.Next();

        if (_controlCounter <= 0)
        {
            _controlCounter = ControlInterval;
            double pitch = _currentNote + mod.PitchSemitones;
            _freq1 = NoteUtil.ToFrequency(pitch);
            _freq2 = NoteUtil.ToFrequency(pitch + patch.Osc2Semitone + patch.Osc2Detune / 100.0);
            double octaves = patch.FilterEnvAmount * FilterEnvOctaves * filterEnv + mod.FilterOctaves;
            _filter.SetParameters(patch.FilterCutoff * Math.Pow(2, octaves), patch.FilterResonance, sampleRate);
        }

        _controlCounter--;

        float mix = (float)patch.OscMix;
        float osc = _osc1.Next(_freq1, sampleRate) * (1 - mix) + _osc2.Next(_freq2, sampleRate) * mix;
        float output = _filter.Process(osc) * ampEnv * Velocity * mod.AmpScale * VoiceGain;
        if (!IsActive)
        {
            // リリースが終わった
            Note = -1;
            IsHeld = false;
            IsSustained = false;
        }

        return output;
    }
}
