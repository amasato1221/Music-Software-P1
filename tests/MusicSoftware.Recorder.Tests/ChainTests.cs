using MusicSoftware.Recorder.Effects;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Tests;

/// <summary>EffectChain / EffectFactory / EffectChainSerializer のテスト。</summary>
public class ChainTests
{
    private static (EffectChain Chain, IEffect A, IEffect B, IEffect C) Three()
    {
        var chain = new EffectChain();
        IEffect a = new ReverbEffect(), b = new DelayEffect(), c = new ChorusEffect();
        chain.Add(a);
        chain.Add(b);
        chain.Add(c);
        return (chain, a, b, c);
    }

    [Fact]
    public void チェーン_追加すると末尾に並び_Changedが発生する()
    {
        var chain = new EffectChain();
        int changed = 0;
        chain.Changed += (_, _) => changed++;
        chain.Add(new ReverbEffect());
        chain.Add(new DelayEffect());
        Assert.Equal(new[] { "reverb", "delay" }, chain.Effects.Select(e => e.TypeId));
        Assert.Equal(2, changed);
        Assert.Throws<ArgumentNullException>(() => chain.Add(null!));
    }

    [Fact]
    public void チェーン_Changedの購読がなくても動く()
    {
        var chain = new EffectChain();
        chain.Add(new ReverbEffect());
        Assert.Single(chain.Effects);
    }

    [Fact]
    public void チェーン_削除_あるものは消えてtrue_ないものはfalse()
    {
        var (chain, a, b, c) = Three();
        Assert.True(chain.Remove(b));
        Assert.Equal(new[] { a, c }, chain.Effects);
        Assert.False(chain.Remove(b));
    }

    [Theory]
    [InlineData(0, 2, true, "delay,chorus,reverb")]
    [InlineData(2, 0, true, "chorus,reverb,delay")]
    [InlineData(1, 1, false, "reverb,delay,chorus")]     // 同じ位置
    [InlineData(-1, 0, false, "reverb,delay,chorus")]    // from が負
    [InlineData(3, 0, false, "reverb,delay,chorus")]     // from が範囲外
    [InlineData(0, -1, false, "reverb,delay,chorus")]    // to が負
    [InlineData(0, 3, false, "reverb,delay,chorus")]     // to が範囲外
    public void チェーン_移動(int from, int to, bool expected, string order)
    {
        var (chain, _, _, _) = Three();
        Assert.Equal(expected, chain.Move(from, to));
        Assert.Equal(order, string.Join(",", chain.Effects.Select(e => e.TypeId)));
    }

    [Fact]
    public void チェーン_まるごと入れ替え_nullは例外()
    {
        var (chain, _, _, _) = Three();
        chain.ReplaceAll(new[] { new NoiseGateEffect() });
        Assert.Equal("noisegate", Assert.Single(chain.Effects).TypeId);
        Assert.Throws<ArgumentNullException>(() => chain.ReplaceAll(null!));
    }

    [Fact]
    public void チェーン_余韻の長さは有効なエフェクトの最大値_空なら0()
    {
        Assert.Equal(0, new EffectChain().TailSeconds);
        var (chain, a, b, _) = Three();
        Assert.Equal(b.TailSeconds, chain.TailSeconds, 6);   // ディレイ（約2.65秒）が最大
        b.Enabled = false;
        Assert.Equal(a.TailSeconds, chain.TailSeconds, 6);   // 無効なものは数えない → リバーブ 1.5秒
    }

    [Fact]
    public void チェーン_並び順にかかり_Attachで包める_Resetで状態が消える()
    {
        var chain = new EffectChain();
        var delay = new DelayEffect();
        delay.FindParameter("time")!.Value = 1;
        delay.FindParameter("mix")!.Value = 100;
        delay.FindParameter("feedback")!.Value = 0;
        var dist = new DistortionEffect();
        dist.FindParameter("output")!.Value = 0;
        chain.Add(delay);
        chain.Add(dist);

        var input = new float[100];
        input[0] = 0.5f;
        ISampleProvider p = chain.Attach(new ArraySampleProvider(input, 1000, 1));
        Assert.Equal(1000, p.WaveFormat.SampleRate);
        var buffer = new float[100];
        Assert.Equal(100, p.Read(buffer));
        Assert.Equal(0f, buffer[0]);
        Assert.Equal(MathF.Tanh(0.5f * 10f), buffer[1], 4);   // ディレイのあとに歪み

        chain.Process(new float[] { 1f }, 1000, 1);
        chain.Reset();
        var after = new float[3];
        chain.Process(after, 1000, 1);
        Assert.All(after, v => Assert.Equal(0f, v));
        Assert.Throws<ArgumentNullException>(() => chain.Attach(null!));
    }

    // ── EffectFactory ──

    [Theory]
    [InlineData("reverb", typeof(ReverbEffect))]
    [InlineData("delay", typeof(DelayEffect))]
    [InlineData("chorus", typeof(ChorusEffect))]
    [InlineData("distortion", typeof(DistortionEffect))]
    [InlineData("compressor", typeof(CompressorEffect))]
    [InlineData("noisegate", typeof(NoiseGateEffect))]
    [InlineData("eq", typeof(EqEffect))]
    [InlineData("filter", typeof(FilterEffect))]
    [InlineData("saturation", typeof(SaturationEffect))]
    [InlineData("flanger", typeof(FlangerEffect))]
    [InlineData("phaser", typeof(PhaserEffect))]
    [InlineData("tremolo", typeof(TremoloEffect))]
    [InlineData("pitchcorrection", typeof(PitchCorrectionEffect))]
    public void 種類_IDから作れる_一覧の名前と一致する(string id, Type type)
    {
        IEffect effect = EffectFactory.Create(id);
        Assert.IsType(type, effect);
        Assert.Equal(EffectFactory.Types.Single(t => t.TypeId == id).Name, effect.Name);
    }

    [Fact]
    public void 種類_知らないIDはnullまたは例外()
    {
        Assert.Null(EffectFactory.TryCreate("unknown"));
        Assert.Null(EffectFactory.TryCreate(null));
        Assert.Throws<ArgumentException>(() => EffectFactory.Create("unknown"));
        Assert.Equal(18, EffectFactory.Types.Count);
    }

    // ── EffectChainSerializer ──

    [Fact]
    public void 保存内容_往復で同じ並びと値になる()
    {
        var (chain, _, b, _) = Three();
        b.Enabled = false;
        b.Parameters[0].Value = 123;
        List<EffectState> states = EffectChainSerializer.ToStates(chain);
        List<IEffect> restored = EffectChainSerializer.CreateEffects(states);
        Assert.Equal(new[] { "reverb", "delay", "chorus" }, restored.Select(e => e.TypeId));
        Assert.False(restored[1].Enabled);
        Assert.Equal(123, restored[1].Parameters[0].Value);
        Assert.Throws<ArgumentNullException>(() => EffectChainSerializer.ToStates(null!));
    }

    [Fact]
    public void 保存内容_知らない種類とnullは飛ばし_知らないキーは無視し_足りないキーは初期値()
    {
        var states = new List<EffectState>
        {
            new() { Type = "unknown" },
            null!,
            new() { Type = "delay", Values = new() { ["time"] = 100, ["xxx"] = 5 } },
            new() { Type = "reverb", Values = null! },
        };
        List<IEffect> effects = EffectChainSerializer.CreateEffects(states);
        Assert.Equal(new[] { "delay", "reverb" }, effects.Select(e => e.TypeId));
        Assert.Equal(new[] { 100f, 35f, 30f }, effects[0].Parameters.Select(p => p.Value));
        Assert.Equal(new[] { 50f, 1.5f, 25f }, effects[1].Parameters.Select(p => p.Value));
        Assert.Empty(EffectChainSerializer.CreateEffects(null));
    }

    [Fact]
    public void 保存内容_既定の並びはノイズゲートON_リバーブON_ディレイOFF()
    {
        List<IEffect> effects = EffectChainSerializer.CreateEffects(EffectChainSerializer.DefaultStates());
        Assert.Equal(new[] { "noisegate", "reverb", "delay" }, effects.Select(e => e.TypeId));
        Assert.Equal(new[] { true, true, false }, effects.Select(e => e.Enabled));
    }
}
