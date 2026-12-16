using MusicSoftware.Audio.Music;

namespace MusicSoftware.Synth.Engine;

/// <summary>音を揺らす量など、全ボイス共通の変化量（1サンプル分）。</summary>
/// <param name="PitchSemitones">音程のずれ（半音。ピッチベンド＋LFO）</param>
/// <param name="FilterOctaves">カットオフのずれ（オクターブ。LFO）</param>
/// <param name="AmpScale">音量の倍率（LFO のトレモロ）</param>
internal readonly record struct Modulation(double PitchSemitones, double FilterOctaves, float AmpScale);

/// <summary>
/// ボイス（1音分の発音部）。オシレーター2基（ユニゾンで最大8組）→ ミックス → フィルター → アンプ。
/// ユニゾンを左右に広げるときは左右別のフィルターを使う。音声スレッドだけが触る。
/// </summary>
internal sealed class Voice
{
    /// <summary>周波数・カットオフを計算し直す間隔（サンプル数）</summary>
    internal const int ControlInterval = 16;

    /// <summary>フィルターエンベロープが 1 のときに動くオクターブ数</summary>
    internal const double FilterEnvOctaves = 5;

    /// <summary>1ボイスの音量（16音重ねても割れにくくする）</summary>
    internal const float VoiceGain = 0.25f;

    private readonly Oscillator[] _osc1 = new Oscillator[SynthPatch.MaxUnisonVoices];
    private readonly Oscillator[] _osc2 = new Oscillator[SynthPatch.MaxUnisonVoices];
    private readonly double[] _ratio = new double[SynthPatch.MaxUnisonVoices];
    private readonly float[] _gainLeft = new float[SynthPatch.MaxUnisonVoices];
    private readonly float[] _gainRight = new float[SynthPatch.MaxUnisonVoices];
    private readonly StateVariableFilter _filter = new();
    private readonly StateVariableFilter _filterRight = new();
    private int _unison = 1;
    private bool _stereo;
    private float _unisonGain = 1f;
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
        for (int u = 0; u < SynthPatch.MaxUnisonVoices; u++)
        {
            int n = index * SynthPatch.MaxUnisonVoices * 2 + u * 2;
            _osc1[u] = new Oscillator((uint)(n + 1) * 2654435761u);
            _osc2[u] = new Oscillator((uint)(n + 2) * 2654435761u);
        }

        _ratio[0] = 1;
        _gainLeft[0] = 1;
        _gainRight[0] = 1;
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

    /// <summary>今のユニゾンの重ね数（確認用）</summary>
    internal int UnisonCount => _unison;

    /// <summary>左右別に作っているか（確認用）</summary>
    internal bool IsStereo => _stereo;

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
                _filterRight.Reset();
                ResetPhases();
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
        for (int u = 0; u < SynthPatch.MaxUnisonVoices; u++)
        {
            _osc1[u].Waveform = patch.Osc1Waveform;
            _osc2[u].Waveform = patch.Osc2Waveform;
        }

        ApplyUnison(patch);
        _filter.Mode = patch.FilterMode;
        _filterRight.Mode = patch.FilterMode;
        AmpEnvelope.Configure(patch.AmpAttack, patch.AmpDecay, patch.AmpSustain, patch.AmpRelease, sampleRate);
        FilterEnvelope.Configure(patch.FilterAttack, patch.FilterDecay, patch.FilterSustain, patch.FilterRelease, sampleRate);
        _controlCounter = 0;
    }

    /// <summary>1サンプル分の音を作る（左右）。鳴っていなければ 0。ユニゾンを広げないときは左右とも同じ値。</summary>
    public (float Left, float Right) Render(SynthPatch patch, in Modulation mod, int sampleRate)
    {
        if (!IsActive)
        {
            return (0, 0);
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
            double cutoff = patch.FilterCutoff * Math.Pow(2, octaves);
            _filter.SetParameters(cutoff, patch.FilterResonance, sampleRate);
            if (_stereo)
            {
                _filterRight.SetParameters(cutoff, patch.FilterResonance, sampleRate);
            }
        }

        _controlCounter--;

        float mix = (float)patch.OscMix;
        float gain = ampEnv * Velocity * mod.AmpScale * VoiceGain;
        float left;
        float right;
        if (_unison == 1)
        {
            float osc = _osc1[0].Next(_freq1, sampleRate) * (1 - mix) + _osc2[0].Next(_freq2, sampleRate) * mix;
            left = _filter.Process(osc) * gain;
            right = left;
        }
        else
        {
            float sumLeft = 0;
            float sumRight = 0;
            for (int u = 0; u < _unison; u++)
            {
                float osc = _osc1[u].Next(_freq1 * _ratio[u], sampleRate) * (1 - mix)
                    + _osc2[u].Next(_freq2 * _ratio[u], sampleRate) * mix;
                sumLeft += osc * _gainLeft[u];
                sumRight += osc * _gainRight[u];
            }

            left = _filter.Process(sumLeft * _unisonGain) * gain;
            right = _stereo ? _filterRight.Process(sumRight * _unisonGain) * gain : left;
        }

        if (!IsActive)
        {
            // リリースが終わった
            Note = -1;
            IsHeld = false;
            IsSustained = false;
        }

        return (left, right);
    }

    /// <summary>
    /// ユニゾンの音程の比と左右の音量を決める。重ねた音は -デチューン～+デチューンに等間隔で並べ、
    /// 広がりに合わせて左右へ振り分ける（中央は左右とも 1、端は片側が 1－広がり）。
    /// 重ねるほど大きくならないよう、全体を 1/√重ね数 にする。
    /// </summary>
    internal void ApplyUnison(SynthPatch patch)
    {
        int count = Math.Clamp(patch.UnisonVoices, 1, SynthPatch.MaxUnisonVoices);
        if (count != _unison && IsActive)
        {
            // 鳴っている途中で増えた分は、ずらした位相から始める
            for (int u = _unison; u < count; u++)
            {
                _osc1[u].Reset(StartPhase(u));
                _osc2[u].Reset(StartPhase(u + 3));
            }
        }

        _unison = count;
        _stereo = count > 1 && patch.UnisonSpread > 0;
        _unisonGain = (float)(1 / Math.Sqrt(count));
        for (int u = 0; u < count; u++)
        {
            double position = count == 1 ? 0 : u * 2.0 / (count - 1) - 1;
            _ratio[u] = Math.Pow(2, position * patch.UnisonDetune / 1200.0);
            double pan = position * patch.UnisonSpread;
            _gainLeft[u] = (float)Math.Min(1, 1 - pan);
            _gainRight[u] = (float)Math.Min(1, 1 + pan);
        }
    }

    /// <summary>ユニゾンの音ごとの始めの位相（同じ位相で重なって打ち消し合わないようにずらす。1つ目は 0）。</summary>
    internal static double StartPhase(int index) => index * 0.618033988749895 % 1.0;

    /// <summary>オシレーターの位相を初期化する。</summary>
    private void ResetPhases()
    {
        for (int u = 0; u < SynthPatch.MaxUnisonVoices; u++)
        {
            _osc1[u].Reset(_unison == 1 ? 0 : StartPhase(u));
            _osc2[u].Reset(_unison == 1 ? 0 : StartPhase(u + 3));
        }
    }
}
