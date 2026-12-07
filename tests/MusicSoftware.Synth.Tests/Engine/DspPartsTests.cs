using MusicSoftware.Synth.Engine;

namespace MusicSoftware.Synth.Tests.Engine;

/// <summary>オシレーター・エンベロープ・フィルター・LFO・値の変換のテスト。</summary>
public class DspPartsTests
{
    private const int Rate = 48000;

    // ---- Oscillator ----

    [Theory]
    [InlineData(OscWaveform.Sine, 0f)]
    [InlineData(OscWaveform.Triangle, -1f)]
    public void オシレーター_位相0の値(OscWaveform waveform, float expected)
    {
        var osc = new Oscillator { Waveform = waveform };
        Assert.Equal(expected, osc.Next(100, Rate), 3);
    }

    [Fact]
    public void オシレーター_矩形波_前半は正_後半は負()
    {
        var osc = new Oscillator { Waveform = OscWaveform.Square };
        float[] values = Enumerable.Range(0, 480).Select(_ => osc.Next(100, Rate)).ToArray();
        Assert.True(values[100] > 0.9f);
        Assert.True(values[340] < -0.9f);
    }

    [Fact]
    public void オシレーター_ノコギリ波_上昇する()
    {
        var osc = new Oscillator { Waveform = OscWaveform.Saw };
        float[] values = Enumerable.Range(0, 480).Select(_ => osc.Next(100, Rate)).ToArray();
        Assert.True(values[100] < values[200]);
        Assert.True(values[200] < values[300]);
    }

    [Fact]
    public void オシレーター_ノイズ_範囲内でばらつく()
    {
        var osc = new Oscillator(0) { Waveform = OscWaveform.Noise };
        float[] values = Enumerable.Range(0, 1000).Select(_ => osc.Next(100, Rate)).ToArray();
        Assert.All(values, v => Assert.InRange(v, -1f, 1f));
        Assert.True(values.Distinct().Count() > 900);
    }

    [Fact]
    public void オシレーター_周波数0以下_位相が進まない()
    {
        var osc = new Oscillator();
        osc.Next(0, Rate);
        osc.Next(-5, Rate);
        Assert.Equal(0, osc.Phase);
    }

    [Fact]
    public void オシレーター_高すぎる周波数_ナイキスト未満に抑える_Resetで0()
    {
        var osc = new Oscillator();
        osc.Next(100000, Rate);
        Assert.Equal(0.499, osc.Phase, 6);
        osc.Reset();
        Assert.Equal(0, osc.Phase);
    }

    [Fact]
    public void PolyBlep_各区間()
    {
        Assert.Equal(0, Oscillator.PolyBlep(0.5, 0));            // dt <= 0
        Assert.Equal(-1, Oscillator.PolyBlep(0, 0.1), 6);         // t < dt（段差の直後）
        Assert.Equal(1, Oscillator.PolyBlep(1, 0.1), 6);          // t > 1 - dt（段差の直前）
        Assert.Equal(0, Oscillator.PolyBlep(0.5, 0.1));          // それ以外
    }

    [Fact]
    public void Wrap_1以上は1を引く()
    {
        Assert.Equal(0.25, Oscillator.Wrap(1.25), 6);
        Assert.Equal(0.75, Oscillator.Wrap(0.75), 6);
    }

    // ---- AdsrEnvelope ----

    [Fact]
    public void エンベロープ_ADSRの順に進み_リリースで停止()
    {
        var env = new AdsrEnvelope();
        env.Configure(0.001, 0.001, 0.5, 0.001, Rate);
        Assert.False(env.IsActive);
        env.Start();
        Assert.Equal(EnvelopeStage.Attack, env.Stage);
        for (int i = 0; i < 48; i++)
        {
            env.Next();
        }

        Assert.Equal(EnvelopeStage.Decay, env.Stage);
        Assert.Equal(1f, env.Level, 3);
        for (int i = 0; i < 48; i++)
        {
            env.Next();
        }

        Assert.Equal(EnvelopeStage.Sustain, env.Stage);
        Assert.Equal(0.5f, env.Next(), 3);
        env.Release();
        Assert.Equal(EnvelopeStage.Release, env.Stage);
        for (int i = 0; i < 48; i++)
        {
            env.Next();
        }

        Assert.Equal(EnvelopeStage.Idle, env.Stage);
        Assert.Equal(0f, env.Level);
        Assert.Equal(0f, env.Next());
    }

    [Fact]
    public void エンベロープ_停止中のReleaseは何もしない_Resetで0()
    {
        var env = new AdsrEnvelope();
        env.Release();
        Assert.Equal(EnvelopeStage.Idle, env.Stage);
        env.Configure(0, 1, 1, 1, Rate);   // 0 秒は最小値に丸める
        env.Start();
        env.Next();
        Assert.True(env.Level > 0);
        env.Reset();
        Assert.Equal(EnvelopeStage.Idle, env.Stage);
        Assert.Equal(0f, env.Level);
    }

    // ---- StateVariableFilter ----

    private static float Settle(StateVariableFilter f, Func<int, float> input, int count = 4800)
    {
        float y = 0;
        for (int i = 0; i < count; i++)
        {
            y = f.Process(input(i));
        }

        return y;
    }

    [Fact]
    public void フィルター_ローパスは直流を通し_ハイパスは止める_バンドパスも止める()
    {
        var lp = new StateVariableFilter { Mode = FilterMode.LowPass };
        lp.SetParameters(1000, 0, Rate);
        Assert.Equal(1f, Settle(lp, _ => 1f), 2);

        var hp = new StateVariableFilter { Mode = FilterMode.HighPass };
        hp.SetParameters(1000, 0, Rate);
        Assert.Equal(0f, Settle(hp, _ => 1f), 2);

        var bp = new StateVariableFilter { Mode = FilterMode.BandPass };
        bp.SetParameters(1000, 0, Rate);
        Assert.Equal(0f, Settle(bp, _ => 1f), 2);
    }

    [Fact]
    public void フィルター_ローパスは高い音を弱める_範囲外のカットオフを丸める_Reset()
    {
        var lp = new StateVariableFilter();
        lp.SetParameters(1, 2, Rate);          // 20Hz・レゾナンス 1 に丸める
        float peak = 0;
        for (int i = 0; i < 4800; i++)
        {
            peak = Math.Max(peak, Math.Abs(lp.Process(i % 2 == 0 ? 1f : -1f)));
        }

        Assert.True(peak < 0.05f);
        lp.SetParameters(1e9, -1, Rate);       // 上限・レゾナンス 0 に丸める
        lp.Reset();
        Assert.Equal(0f, lp.Process(0f));
    }

    // ---- Lfo ----

    [Theory]
    [InlineData(LfoWaveform.Sine, 0f)]
    [InlineData(LfoWaveform.Triangle, -1f)]
    [InlineData(LfoWaveform.Square, 1f)]
    [InlineData(LfoWaveform.Saw, -1f)]
    [InlineData(LfoWaveform.Random, 0f)]
    public void LFO_位相0の値(LfoWaveform waveform, float expected)
    {
        var lfo = new Lfo { Waveform = waveform };
        Assert.Equal(expected, lfo.Next(1, Rate), 3);
    }

    [Fact]
    public void LFO_矩形波_後半は負()
    {
        var lfo = new Lfo { Waveform = LfoWaveform.Square };
        float last = 0;
        for (int i = 0; i < 30000; i++)
        {
            last = lfo.Next(1, Rate);
        }

        Assert.Equal(-1f, last);
    }

    [Fact]
    public void LFO_ランダム_1周期ごとに値が変わる_負の速さは止まる_Reset()
    {
        var lfo = new Lfo { Waveform = LfoWaveform.Random };
        lfo.Next(Rate, Rate);                  // 1サンプルで1周期
        float a = lfo.Next(Rate, Rate);
        float b = lfo.Next(Rate, Rate);
        Assert.NotEqual(a, b);
        Assert.InRange(a, -1f, 1f);
        lfo.Reset();
        Assert.Equal(0f, lfo.Next(-1, Rate));
        Assert.Equal(0f, lfo.Next(-1, Rate));
    }

    // ---- ParamScale ----

    [Fact]
    public void つまみ変換_両端と中間と範囲外()
    {
        Assert.Equal(20, ParamScale.FromKnob(0, 20, 20000), 6);
        Assert.Equal(20000, ParamScale.FromKnob(1, 20, 20000), 3);
        Assert.Equal(Math.Sqrt(20 * 20000.0), ParamScale.FromKnob(0.5, 20, 20000), 3);
        Assert.Equal(20, ParamScale.FromKnob(double.NaN, 20, 20000), 6);
        Assert.Equal(20000, ParamScale.FromKnob(5, 20, 20000), 3);

        Assert.Equal(0, ParamScale.ToKnob(double.NaN, 20, 20000));
        Assert.Equal(0, ParamScale.ToKnob(10, 20, 20000));
        Assert.Equal(0, ParamScale.ToKnob(20, 20, 20000));
        Assert.Equal(1, ParamScale.ToKnob(20000, 20, 20000));
        Assert.Equal(1, ParamScale.ToKnob(30000, 20, 20000));
        Assert.Equal(0.5, ParamScale.ToKnob(Math.Sqrt(20 * 20000.0), 20, 20000), 6);
    }
}
