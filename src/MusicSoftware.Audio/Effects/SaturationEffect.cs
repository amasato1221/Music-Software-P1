using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Effects;

/// <summary>
/// サチュレーション（アナログ機材を通したような温かみ・厚みを足す）。
/// モード：テープ（なめらか）、真空管（非対称で偶数倍音）、トランジスタ（硬め）、ハード（はっきり歪む）。
/// ドライブを上げても音量が大きく変わらないよう、最大振幅で割って揃える。
/// </summary>
public sealed class SaturationEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "saturation";

    /// <summary>モードの選択肢</summary>
    public static IReadOnlyList<string> ModeLabels { get; } = new[] { "テープ", "真空管", "トランジスタ", "ハード" };

    private const double ToneFrequency = 3000;
    private const float DcBlockR = 0.995f;
    private const float TubeBias = 0.2f;

    private BiQuadFilter[] _tone = Array.Empty<BiQuadFilter>();
    private float[] _dcX = Array.Empty<float>();
    private float[] _dcY = Array.Empty<float>();
    private float _appliedTone = float.NaN;

    /// <summary>作成する。</summary>
    public SaturationEffect()
        : base(Id, "サチュレーション",
            new EffectParameter { Key = "mode", Name = "モード", Min = 0, Max = 3, Default = 0, Labels = ModeLabels },
            new EffectParameter { Key = "drive", Name = "ドライブ", Min = 0, Max = 30, Default = 12, Unit = "dB" },
            new EffectParameter { Key = "tone", Name = "トーン", Min = -12, Max = 12, Default = 0, Unit = "dB" },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 100, Unit = "%" },
            new EffectParameter { Key = "output", Name = "出力", Min = -24, Max = 6, Default = 0, Unit = "dB" })
    {
    }

    /// <summary>モードごとの波形の曲げ方（入力 0 で出力 0）。</summary>
    /// <param name="mode">0=テープ、1=真空管、2=トランジスタ、3=ハード</param>
    /// <param name="x">入力</param>
    public static float Shape(int mode, float x) => mode switch
    {
        0 => MathF.Tanh(x),
        1 => MathF.Tanh(x + TubeBias) - MathF.Tanh(TubeBias),
        2 => Cubic(x),
        _ => Math.Clamp(x, -1f, 1f),
    };

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (BiQuadFilter f in _tone)
        {
            f.Reset();
        }

        Array.Clear(_dcX);
        Array.Clear(_dcY);
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        _tone = new BiQuadFilter[Channels];
        for (int ch = 0; ch < Channels; ch++)
        {
            _tone[ch] = new BiQuadFilter(BiQuadType.HighShelf, SampleRate, ToneFrequency, 0.707, Param(2));
        }

        _appliedTone = Param(2);
        _dcX = new float[Channels];
        _dcY = new float[Channels];
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        if (_appliedTone != Param(2))
        {
            _appliedTone = Param(2);
            foreach (BiQuadFilter f in _tone)
            {
                f.Configure(BiQuadType.HighShelf, SampleRate, ToneFrequency, 0.707, _appliedTone);
            }
        }

        int mode = Parameters[0].Index;
        float drive = DbToGain(Param(1));
        float normalize = 1 / Shape(mode, drive);
        float mix = Param(3) / 100f;
        float output = DbToGain(Param(4));
        int channels = Channels;
        for (int i = 0; i < samples.Length; i++)
        {
            int ch = i % channels;
            float dry = samples[i];
            float shaped = Shape(mode, dry * drive) * normalize;

            // 非対称な曲げで生じる直流分を取り除く（1次ハイパス）
            float dc = shaped - _dcX[ch] + DcBlockR * _dcY[ch];
            _dcX[ch] = shaped;
            _dcY[ch] = dc;

            float wet = _tone[ch].Transform(dc);
            samples[i] = Blend(dry, wet, mix) * output;
        }
    }

    /// <summary>3次式のソフトクリップ（|x|≥1 で ±1 に張り付く。tanh より角が硬い）。</summary>
    private static float Cubic(float x)
    {
        if (x >= 1)
        {
            return 1;
        }

        if (x <= -1)
        {
            return -1;
        }

        return 1.5f * (x - x * x * x / 3);
    }
}
