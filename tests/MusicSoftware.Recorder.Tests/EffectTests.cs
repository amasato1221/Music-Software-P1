using MusicSoftware.Recorder.Effects;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Tests;

/// <summary>エフェクト（EffectParameter / EffectBase / 6種類）のテスト。</summary>
public class EffectTests
{
    private static float Peak(ReadOnlySpan<float> s)
    {
        float p = 0;
        foreach (float v in s)
        {
            p = Math.Max(p, Math.Abs(v));
        }

        return p;
    }

    private static float[] Impulse(int frames, int channels)
    {
        var s = new float[frames * channels];
        for (int ch = 0; ch < channels; ch++)
        {
            s[ch] = 1f;
        }

        return s;
    }

    // ── EffectParameter ──

    [Theory]
    [InlineData(50f, 50f)]
    [InlineData(-10f, 0f)]
    [InlineData(500f, 100f)]
    [InlineData(float.NaN, 25f)]
    public void パラメーター_値は範囲内に収まる_NaNは初期値(float input, float expected)
    {
        var p = new EffectParameter { Key = "k", Name = "n", Min = 0, Max = 100, Default = 25 };
        p.Value = input;
        Assert.Equal(expected, p.Value);
        Assert.Equal("", p.Unit);
    }

    // ── EffectBase ──

    [Fact]
    public void 共通_作成時は初期値で有効()
    {
        var reverb = new ReverbEffect();
        Assert.True(reverb.Enabled);
        Assert.Equal(new[] { 50f, 1.5f, 25f }, reverb.Parameters.Select(p => p.Value));
        Assert.Equal(0, reverb.SampleRate);
        Assert.Equal(0, reverb.Channels);
        Assert.Equal(ReverbEffect.Id, reverb.TypeId);
        Assert.Equal("リバーブ", reverb.Name);
    }

    [Fact]
    public void 共通_準備前にProcess_例外()
    {
        var delay = new DelayEffect();
        Assert.Throws<InvalidOperationException>(() => delay.Process(new float[4]));
    }

    [Fact]
    public void 共通_無効ならProcessしても音は変わらない_準備前でも例外にならない()
    {
        var dist = new DistortionEffect { Enabled = false };
        float[] s = { 0.5f, -0.5f };
        dist.Process(s);
        Assert.Equal(new[] { 0.5f, -0.5f }, s);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(48000, 0)]
    public void 共通_Prepareの引数が0以下_例外(int rate, int channels)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DelayEffect().Prepare(rate, channels));
    }

    [Fact]
    public void 共通_Prepare_同じ値なら作り直さない_違う値なら作り直す()
    {
        var delay = new DelayEffect();
        delay.FindParameter("time")!.Value = 1;     // 1ms = 48 サンプル
        delay.FindParameter("mix")!.Value = 100;
        delay.Prepare(48000, 2);
        delay.Process(Impulse(48, 2));   // バッファに音が入る
        delay.Prepare(48000, 2);         // 同じ → 状態は残る
        float[] next = new float[4];
        delay.Process(next);
        Assert.Equal(1f, next[0]);

        delay.Prepare(44100, 2);  // 周波数が違う → 作り直し（状態は消える）
        Assert.Equal(44100, delay.SampleRate);
        delay.Prepare(44100, 1);  // チャンネルが違う → 作り直し
        Assert.Equal(1, delay.Channels);
        float[] silent = new float[4];
        delay.Process(silent);
        Assert.Equal(0f, Peak(silent));
    }

    [Fact]
    public void 共通_FindParameter_ないキーはnull()
    {
        Assert.Null(new ReverbEffect().FindParameter("nothing"));
        Assert.NotNull(new ReverbEffect().FindParameter("mix"));
    }

    [Fact]
    public void 共通_Attach_入力を包んでエフェクトをかける_nullは例外()
    {
        var dist = new DistortionEffect();
        dist.FindParameter("output")!.Value = 0;
        ISampleProvider p = dist.Attach(new ArraySampleProvider(new float[] { 0.5f, 0.5f, 0.5f }, 48000, 1));
        Assert.Equal(48000, dist.SampleRate);
        Assert.Equal(1, p.WaveFormat.Channels);
        var buffer = new float[8];
        int read = p.Read(buffer);
        Assert.Equal(3, read);
        Assert.Equal(MathF.Tanh(0.5f * 10f), buffer[0], 3);
        Assert.Throws<ArgumentNullException>(() => dist.Attach(null!));
    }

    // ── リバーブ ──

    [Fact]
    public void リバーブ_インパルスに残響がつく_ミックス0なら素通し()
    {
        var reverb = new ReverbEffect();
        reverb.Prepare(48000, 2);
        float[] s = Impulse(48000, 2);
        reverb.Process(s);
        // 0.1秒以降にも音が残っている
        Assert.True(Peak(s.AsSpan(9600)) > 0.0001f);
        Assert.Equal(1.5, reverb.TailSeconds, 3);

        reverb.Reset();
        reverb.FindParameter("mix")!.Value = 0;
        float[] dry = Impulse(1000, 2);
        reverb.Process(dry);
        Assert.Equal(1f, dry[0]);
        Assert.Equal(0f, Peak(dry.AsSpan(2)));
    }

    [Fact]
    public void リバーブ_残響時間が長いほど後半の音が大きい_部屋の大きさを変えても動く()
    {
        float Tail(float decay, float size)
        {
            var r = new ReverbEffect();
            r.FindParameter("decay")!.Value = decay;
            r.FindParameter("size")!.Value = size;
            r.FindParameter("mix")!.Value = 100;
            r.Prepare(44100, 1);
            float[] s = Impulse(44100, 1);
            r.Process(s);
            return Peak(s.AsSpan(30000));
        }

        Assert.True(Tail(5f, 50) > Tail(0.3f, 50));
        Assert.True(Tail(2f, 0) > 0);
        Assert.True(Tail(2f, 100) > 0);
    }

    [Fact]
    public void リバーブ_処理の途中で部屋の大きさを変えても範囲外にならない()
    {
        var r = new ReverbEffect();
        r.Prepare(48000, 2);
        r.FindParameter("size")!.Value = 100;
        r.Process(Impulse(20000, 2));
        r.FindParameter("size")!.Value = 0;   // 遅延が短くなる → 読み書き位置を丸める
        float[] s = new float[2000];
        r.Process(s);
        Assert.True(s.All(float.IsFinite));
        r.Reset();
        float[] silent = new float[200];
        r.Process(silent);
        Assert.Equal(0f, Peak(silent));
    }

    [Fact]
    public void リバーブ_Reset_準備前でも例外にならない()
    {
        new ReverbEffect().Reset();
    }

    // ── ディレイ ──

    [Fact]
    public void ディレイ_設定した時間後に音が返ってくる_フィードバックで繰り返す()
    {
        var delay = new DelayEffect();
        delay.FindParameter("time")!.Value = 10;     // 10ms = 480 サンプル
        delay.FindParameter("feedback")!.Value = 50;
        delay.FindParameter("mix")!.Value = 100;
        delay.Prepare(48000, 1);
        float[] s = Impulse(2000, 1);
        delay.Process(s);
        Assert.Equal(0f, s[0]);
        Assert.Equal(1f, s[480], 4);
        Assert.Equal(0.5f, s[960], 4);
        Assert.Equal(0.25f, s[1440], 4);
    }

    [Fact]
    public void ディレイ_初期値とReset()
    {
        var delay = new DelayEffect();
        Assert.Equal(new[] { 350f, 35f, 30f }, delay.Parameters.Select(p => p.Value));
        delay.Prepare(48000, 2);
        delay.Process(Impulse(100, 2));
        delay.Reset();
        delay.FindParameter("time")!.Value = 1;
        delay.FindParameter("mix")!.Value = 100;
        float[] s = new float[200];
        delay.Process(s);
        Assert.Equal(0f, Peak(s));
    }

    [Theory]
    [InlineData(0f, 0.35)]          // フィードバックなし → 遅延時間そのもの
    [InlineData(50f, 0.35 * (1 + 9.965784284662087))]
    [InlineData(95f, 10.0)]         // 長すぎるときは 10 秒まで
    public void ディレイ_余韻の長さ(float feedback, double expected)
    {
        var delay = new DelayEffect();
        delay.FindParameter("feedback")!.Value = feedback;
        Assert.Equal(expected, delay.TailSeconds, 3);
    }

    // ── コーラス ──

    [Fact]
    public void コーラス_遅れた音が重なる_Resetで消える()
    {
        var chorus = new ChorusEffect();
        chorus.FindParameter("mix")!.Value = 100;
        chorus.Prepare(48000, 2);
        float[] s = Impulse(48000, 2);
        chorus.Process(s);
        Assert.Equal(0f, s[0]);
        Assert.True(Peak(s.AsSpan(0, 2400)) > 0.1f);   // 50ms 以内に遅れた音が出る
        Assert.Equal(0.025, chorus.TailSeconds, 6);

        chorus.Reset();
        float[] silent = new float[200];
        chorus.Process(silent);
        Assert.Equal(0f, Peak(silent));
    }

    [Fact]
    public void コーラス_長く処理しても揺れの位相があふれない()
    {
        var chorus = new ChorusEffect();
        chorus.FindParameter("rate")!.Value = 5;
        chorus.Prepare(8000, 1);
        float[] s = TestAudio.Sine(440, 8000, 8000 * 3);
        chorus.Process(s);
        Assert.True(s.All(float.IsFinite));
    }

    // ── ディストーション ──

    [Fact]
    public void ディストーション_tanhで歪む_ミックス0なら素通し()
    {
        var dist = new DistortionEffect();
        dist.Prepare(48000, 1);
        Assert.Equal(0, dist.TailSeconds);
        float[] s = { 0.1f, -0.1f };
        dist.Process(s);
        float expected = MathF.Tanh(0.1f * 10f) * (float)Math.Pow(10, -6 / 20.0);
        Assert.Equal(expected, s[0], 4);
        Assert.Equal(-expected, s[1], 4);

        dist.FindParameter("mix")!.Value = 0;
        float[] dry = { 0.3f };
        dist.Process(dry);
        Assert.Equal(0.3f, dry[0], 6);
        dist.Reset();
    }

    // ── コンプレッサー ──

    [Fact]
    public void コンプレッサー_しきい値を超える音を抑える_小さい音はそのまま()
    {
        var comp = new CompressorEffect();
        comp.FindParameter("attack")!.Value = 0.1f;
        comp.Prepare(48000, 2);
        float[] loud = TestAudio.Sine(100, 48000, 4800, 2, 1.0f);
        comp.Process(loud);
        Assert.True(comp.GainReductionDb > 5);
        Assert.True(Peak(loud.AsSpan(4000)) < 0.6f);

        comp.Reset();
        Assert.Equal(0, comp.GainReductionDb);
        float[] quiet = TestAudio.Sine(100, 48000, 4800, 2, 0.01f);
        float[] copy = (float[])quiet.Clone();
        comp.Process(quiet);
        Assert.Equal(copy, quiet);
    }

    [Fact]
    public void コンプレッサー_大きい音が終わるとリリースで戻る_メイクアップで持ち上げる()
    {
        var comp = new CompressorEffect();
        comp.FindParameter("makeup")!.Value = 6;
        comp.FindParameter("release")!.Value = 10;
        comp.Prepare(1000, 1);
        float[] s = new float[2000];
        Array.Fill(s, 0.9f, 0, 500);
        Array.Fill(s, 0.001f, 500, 1500);
        comp.Process(s);
        Assert.True(comp.GainReductionDb < 0.01f);
        Assert.Equal(0.001f * (float)Math.Pow(10, 6 / 20.0), s[1999], 5);
    }

    // ── ノイズゲート ──

    [Fact]
    public void ノイズゲート_小さい音を消す_大きい音は通す()
    {
        var gate = new NoiseGateEffect();
        gate.Prepare(48000, 2);
        Assert.Equal(0, gate.CurrentGain);
        float[] noise = TestAudio.Sine(100, 48000, 4800, 2, 0.001f);   // -60dB
        gate.Process(noise);
        Assert.True(Peak(noise) < 0.0001f);

        float[] voice = TestAudio.Sine(100, 48000, 4800, 2, 0.5f);
        gate.Process(voice);
        Assert.True(gate.CurrentGain > 0.99f);
        Assert.True(Peak(voice.AsSpan(4000)) > 0.45f);

        gate.Reset();
        Assert.Equal(0, gate.CurrentGain);
    }
}
