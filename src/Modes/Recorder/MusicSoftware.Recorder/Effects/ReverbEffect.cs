namespace MusicSoftware.Recorder.Effects;

/// <summary>
/// リバーブ（残響）。並列のコムフィルター4本＋直列のオールパスフィルター2本（Schroeder／Freeverb 方式）。
/// 初期値：部屋の大きさ 50%、残響 1.5秒、ミックス 25%（詳細設計書 7.3）。
/// </summary>
public sealed class ReverbEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "reverb";

    // 44.1kHz での遅延サンプル数（Freeverb の値）
    private static readonly int[] CombTunings = { 1116, 1188, 1277, 1356 };
    private static readonly int[] AllPassTunings = { 556, 441 };
    private const int StereoSpread = 23;
    private const float Damping = 0.2f;
    private const float AllPassFeedback = 0.5f;
    private const float MaxRoomScale = 1.5f;

    private float[][][] _comb = Array.Empty<float[][]>();      // [チャンネル][コム][サンプル]
    private float[][][] _allPass = Array.Empty<float[][]>();
    private int[][] _combLength = Array.Empty<int[]>();
    private int[][] _allPassLength = Array.Empty<int[]>();
    private int[][] _combIndex = Array.Empty<int[]>();
    private int[][] _allPassIndex = Array.Empty<int[]>();
    private float[][] _combFilter = Array.Empty<float[]>();
    private readonly float[] _combFeedback = new float[CombTunings.Length];
    private readonly float[] _combNormalize = new float[CombTunings.Length];
    private float _cachedSize = -1;
    private float _cachedDecay = -1;

    /// <summary>作成する。</summary>
    public ReverbEffect()
        : base(Id, "リバーブ",
            new EffectParameter { Key = "size", Name = "部屋の大きさ", Min = 0, Max = 100, Default = 50, Unit = "%" },
            new EffectParameter { Key = "decay", Name = "残響時間", Min = 0.1f, Max = 10, Default = 1.5f, Unit = "秒" },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 25, Unit = "%" })
    {
    }

    /// <inheritdoc />
    public override double TailSeconds => Param(1);

    /// <inheritdoc />
    public override void Reset()
    {
        for (int ch = 0; ch < _comb.Length; ch++)
        {
            for (int i = 0; i < CombTunings.Length; i++)
            {
                Array.Clear(_comb[ch][i]);
                _combIndex[ch][i] = 0;
                _combFilter[ch][i] = 0;
            }

            for (int i = 0; i < AllPassTunings.Length; i++)
            {
                Array.Clear(_allPass[ch][i]);
                _allPassIndex[ch][i] = 0;
            }
        }
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        double rateScale = SampleRate / 44100.0;
        _comb = new float[Channels][][];
        _allPass = new float[Channels][][];
        _combLength = new int[Channels][];
        _allPassLength = new int[Channels][];
        _combIndex = new int[Channels][];
        _allPassIndex = new int[Channels][];
        _combFilter = new float[Channels][];
        for (int ch = 0; ch < Channels; ch++)
        {
            int spread = ch * StereoSpread;
            _comb[ch] = CombTunings.Select(t => new float[(int)((t + spread) * rateScale * MaxRoomScale) + 2]).ToArray();
            _allPass[ch] = AllPassTunings.Select(t => new float[(int)((t + spread) * rateScale) + 2]).ToArray();
            _combLength[ch] = new int[CombTunings.Length];
            _allPassLength[ch] = AllPassTunings.Select(t => Math.Max(1, (int)((t + spread) * rateScale))).ToArray();
            _combIndex[ch] = new int[CombTunings.Length];
            _allPassIndex[ch] = new int[AllPassTunings.Length];
            _combFilter[ch] = new float[CombTunings.Length];
        }

        _cachedSize = -1;
        UpdateCoefficients();
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        UpdateCoefficients();
        float mix = Param(2) / 100f;
        int channels = Channels;
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                int pos = f * channels + ch;
                float dry = samples[pos];
                float wet = ProcessSample(ch, dry);
                samples[pos] = Blend(dry, wet, mix);
            }
        }
    }

    private float ProcessSample(int ch, float input)
    {
        float sum = 0;
        float[][] combs = _comb[ch];
        for (int i = 0; i < combs.Length; i++)
        {
            float[] buf = combs[i];
            int idx = _combIndex[ch][i];
            float output = buf[idx];
            _combFilter[ch][i] = output * (1 - Damping) + _combFilter[ch][i] * Damping;
            buf[idx] = input + _combFilter[ch][i] * _combFeedback[i];
            _combIndex[ch][i] = (idx + 1) % _combLength[ch][i];
            sum += output * _combNormalize[i];
        }

        float value = sum / combs.Length;
        float[][] allPasses = _allPass[ch];
        for (int i = 0; i < allPasses.Length; i++)
        {
            float[] buf = allPasses[i];
            int idx = _allPassIndex[ch][i];
            float bufOut = buf[idx];
            buf[idx] = value + bufOut * AllPassFeedback;
            value = bufOut - value;
            _allPassIndex[ch][i] = (idx + 1) % _allPassLength[ch][i];
        }

        return value;
    }

    /// <summary>部屋の大きさ・残響時間が変わったときだけ、遅延の長さと減衰量を計算し直す。</summary>
    private void UpdateCoefficients()
    {
        float size = Param(0);
        float decay = Param(1);
        if (size == _cachedSize && decay == _cachedDecay)
        {
            return;
        }

        _cachedSize = size;
        _cachedDecay = decay;
        double rateScale = SampleRate / 44100.0;
        double roomScale = 0.5 + size / 100.0;   // 0.5～1.5 倍
        for (int i = 0; i < CombTunings.Length; i++)
        {
            for (int ch = 0; ch < Channels; ch++)
            {
                int length = Math.Max(1, (int)((CombTunings[i] + ch * StereoSpread) * rateScale * roomScale));
                _combLength[ch][i] = length;
                _combIndex[ch][i] %= length;
            }

            // 残響時間（60dB 減衰する時間）からフィードバック量を求める
            double delaySeconds = _combLength[0][i] / (double)SampleRate;
            float g = (float)Math.Pow(10, -3 * delaySeconds / decay);
            _combFeedback[i] = g;
            _combNormalize[i] = (float)Math.Sqrt(1 - g * g);
        }
    }
}
