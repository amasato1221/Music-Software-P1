using MusicSoftware.Recorder.Effects;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Tests;

/// <summary>
/// MirroredEffectChainSampleProvider（試聴用に画面のエフェクトチェーンを写してかける）のテスト。
/// 判定の組み合わせは docs/tests/録音_テスト仕様書.md の MCC 表（R-U-MIR）を参照。
/// </summary>
public class MirroredChainTests
{
    private const int Rate = 48000;

    /// <summary>ファクトリーで作れない種類のエフェクト（写しを作れない場合の確認用）。音量を半分にする。</summary>
    private sealed class UnknownEffect : IEffect
    {
        public string TypeId => "unknown";
        public string Name => "不明";
        public bool Enabled { get; set; } = true;
        public IReadOnlyList<EffectParameter> Parameters { get; } = Array.Empty<EffectParameter>();
        public double TailSeconds => 0;
        public ISampleProvider Attach(ISampleProvider input) => input;
        public void Prepare(int sampleRate, int channels) { }
        public void Process(Span<float> samples)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] *= 0.5f;
            }
        }

        public void Reset() { }
    }

    private static float[] Read(ISampleProvider p, int count)
    {
        var buffer = new float[count];
        int read = p.Read(buffer);
        return buffer[..read];
    }

    private static ArraySampleProvider Source(float[] samples, int channels = 1) => new(samples, Rate, channels);

    private static float[] Constant(int count, float value) => Enumerable.Repeat(value, count).ToArray();

    [Fact]
    public void 作成_引数がnullなら例外_形式は元の音と同じ()
    {
        var chain = new EffectChain();
        ArraySampleProvider src = Source(new float[4], 2);
        Assert.Throws<ArgumentNullException>(() => new MirroredEffectChainSampleProvider(null!, src, () => true));
        Assert.Throws<ArgumentNullException>(() => new MirroredEffectChainSampleProvider(chain, null!, () => true));
        Assert.Throws<ArgumentNullException>(() => new MirroredEffectChainSampleProvider(chain, src, null!));
        var p = new MirroredEffectChainSampleProvider(chain, src, () => true);
        Assert.Same(src.WaveFormat, p.WaveFormat);
        Assert.Empty(p.Copies);   // まだ読んでいない
    }

    [Fact]
    public void 有効ならチェーンと同じ値でかかり_元のエフェクトの状態は変えない()
    {
        var chain = new EffectChain();
        var dist = new DistortionEffect();
        dist.Parameters[0].Value = 40;   // ドライブ最大
        dist.Parameters[1].Value = 0;    // 出力 0dB
        chain.Add(dist);
        var p = new MirroredEffectChainSampleProvider(chain, Source(Constant(100, 0.1f)), () => true);
        float[] output = Read(p, 100);
        float expected = MathF.Tanh(0.1f * 100f);
        Assert.All(output, v => Assert.Equal(expected, v, 4));
        Assert.Equal(0, dist.SampleRate);   // 元のエフェクトは使っていない（Prepare されていない）
        IEffect copy = Assert.Single(p.Copies)!;
        Assert.NotSame(dist, copy);
        Assert.Equal(40, copy.Parameters[0].Value);
    }

    [Fact]
    public void 無効なら素通し_読み終わり0件ならそのまま0を返す()
    {
        var chain = new EffectChain();
        chain.Add(new DistortionEffect());
        float[] input = Constant(10, 0.3f);
        var off = new MirroredEffectChainSampleProvider(chain, Source(input), () => false);
        Assert.Equal(input, Read(off, 10));
        Assert.Empty(off.Copies);   // 無効のあいだは写しも作らない

        var on = new MirroredEffectChainSampleProvider(chain, Source(Array.Empty<float>()), () => true);
        Assert.Empty(Read(on, 10));
        Assert.Empty(on.Copies);
    }

    [Fact]
    public void 試聴中につまみ_ONOFF_並びを変えるとすぐ反映され_同じエフェクトの写しは使い回す()
    {
        var chain = new EffectChain();
        var dist = new DistortionEffect();
        dist.Parameters[2].Value = 0;   // ミックス 0% → 素通しと同じ
        chain.Add(dist);
        var p = new MirroredEffectChainSampleProvider(chain, Source(Constant(400, 0.2f)), () => true);
        Assert.All(Read(p, 100), v => Assert.Equal(0.2f, v, 5));
        IEffect firstCopy = p.Copies[0]!;

        dist.Parameters[2].Value = 100;   // つまみを回す
        Assert.All(Read(p, 100), v => Assert.NotEqual(0.2f, v, 3));

        dist.Enabled = false;             // チェックを外す
        Assert.All(Read(p, 100), v => Assert.Equal(0.2f, v, 5));
        Assert.False(firstCopy.Enabled);

        dist.Enabled = true;
        var gate = new NoiseGateEffect();
        gate.Parameters[0].Value = 0;     // しきい値 0dB → すべて消す
        chain.Add(gate);                  // 並びが変わる
        Assert.All(Read(p, 100), v => Assert.Equal(0f, v, 5));
        Assert.Equal(2, p.Copies.Count);
        Assert.Same(firstCopy, p.Copies[0]);   // 同じエフェクトの写しは使い回す（残響などが途切れない）
    }

    [Fact]
    public void 写しを作れない種類は飛ばす()
    {
        var chain = new EffectChain();
        chain.Add(new UnknownEffect());
        var p = new MirroredEffectChainSampleProvider(chain, Source(Constant(10, 0.4f)), () => true);
        Assert.All(Read(p, 10), v => Assert.Equal(0.4f, v));   // 元の UnknownEffect（半分にする）はかからない
        Assert.Null(Assert.Single(p.Copies));
    }

    [Fact]
    public void ONからOFFそしてONに戻すと前の残響は鳴らない_ONのまま続けると残響が続く()
    {
        bool enabled = true;
        var chain = new EffectChain();
        var reverb = new ReverbEffect();
        reverb.Parameters[1].Value = 10;   // 残響 10 秒
        reverb.Parameters[2].Value = 100;  // ミックス 100%
        chain.Add(reverb);
        var input = new float[Rate * 2];
        input[0] = 1f;   // 最初にインパルス、あとは無音
        var p = new MirroredEffectChainSampleProvider(chain, Source(input), () => enabled);
        Read(p, 4800);
        float[] continued = Read(p, 4800);   // ON のまま → 残響が鳴っている
        Assert.Contains(continued, v => Math.Abs(v) > 1e-4f);

        enabled = false;
        Read(p, 4800);
        enabled = true;                      // OFF → ON：残響は消してから始める
        float[] restarted = Read(p, 4800);
        Assert.All(restarted, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void ステレオでも全チャンネルにかかる()
    {
        var chain = new EffectChain();
        var gate = new NoiseGateEffect();
        gate.Parameters[0].Value = 0;
        chain.Add(gate);
        var p = new MirroredEffectChainSampleProvider(chain, Source(Constant(20, 0.1f), 2), () => true);
        Assert.All(Read(p, 20), v => Assert.Equal(0f, v, 5));
    }
}
