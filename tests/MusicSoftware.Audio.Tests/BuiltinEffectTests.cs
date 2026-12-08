using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Effects;

namespace MusicSoftware.Audio.Tests;

/// <summary>追加した内蔵エフェクト（EQ／フィルター／サチュレーション／フランジャー／フェイザー／トレモロ）と選択肢のテスト。</summary>
public class BuiltinEffectTests
{
    private const int Rate = 48000;

    /// <summary>周波数 freq のサイン波をエフェクトに通し、後半（立ち上がり後）の RMS を返す。</summary>
    private static float RmsThrough(IEffect effect, double freq, int channels = 1, int frames = 9600)
    {
        effect.Prepare(Rate, channels);
        float[] s = TestAudio.Sine(freq, Rate, frames, channels);
        effect.Process(s);
        return TestAudio.Rms(s.AsSpan(s.Length / 2));
    }

    private static float Rms(double freq, int frames = 9600) => TestAudio.Rms(TestAudio.Sine(freq, Rate, frames).AsSpan(frames / 2));

    // ── EffectParameter の選択肢 ──

    [Theory]
    [InlineData(1.4f, 1f, "B")]      // 四捨五入（切り捨て側）
    [InlineData(1.5f, 2f, "C")]      // ちょうど半分は大きい方
    [InlineData(-3f, 0f, "A")]       // 範囲外は最小
    [InlineData(9f, 2f, "C")]        // 範囲外は最大
    [InlineData(float.NaN, 1f, "B")] // NaN は初期値
    public void 選択肢_値は四捨五入した添字になる(float input, float expected, string label)
    {
        var p = new EffectParameter { Key = "k", Name = "n", Min = 0, Max = 2, Default = 1, Labels = new[] { "A", "B", "C" } };
        p.Value = input;
        Assert.Equal(expected, p.Value);
        Assert.Equal((int)expected, p.Index);
        Assert.Equal(label, p.Label);
    }

    [Fact]
    public void 選択肢_ないときは連続値でLabelはnull_空の選択肢もnull()
    {
        var p = new EffectParameter { Key = "k", Name = "n", Min = 0, Max = 10, Default = 0 };
        p.Value = 2.6f;
        Assert.Equal(2.6f, p.Value);
        Assert.Equal(3, p.Index);
        Assert.Null(p.Label);
        Assert.Null(p.Labels);

        var empty = new EffectParameter { Key = "k", Name = "n", Min = 0, Max = 0, Default = 0, Labels = Array.Empty<string>() };
        Assert.Null(empty.Label);
    }

    // ── 一覧 ──

    [Fact]
    public void 一覧_18種類で新しい6種類はキーが重複しない()
    {
        Assert.Equal(18, EffectFactory.Types.Count);   // 12 種類＋自動ピッチ補正（PitchCorrectionTests で確認）＋ギター用5種類（アンプ2・キャビネット・ワウ・ペダルボード）
        foreach (string id in new[] { EqEffect.Id, FilterEffect.Id, SaturationEffect.Id, FlangerEffect.Id, PhaserEffect.Id, TremoloEffect.Id })
        {
            IEffect e = EffectFactory.Create(id);
            Assert.Equal(id, e.TypeId);
            Assert.Equal(e.Parameters.Count, e.Parameters.Select(p => p.Key).Distinct().Count());
            Assert.All(e.Parameters, p => Assert.InRange(p.Default, p.Min, p.Max));
            Assert.All(e.Parameters.Where(p => p.Labels is not null), p => Assert.Equal(p.Labels!.Count - 1, p.Max));
        }
    }

    // ── EQ ──

    [Fact]
    public void EQ_初期値は素通し()
    {
        var eq = new EqEffect();
        Assert.Equal("EQ", eq.Name);
        Assert.Equal(0, eq.TailSeconds);
        Assert.Equal(Rms(1000), RmsThrough(eq, 1000), 3);
    }

    [Theory]
    [InlineData("low.gain", 50.0, 12f, true)]     // 低域を上げると 50Hz が大きくなる
    [InlineData("low.gain", 50.0, -12f, false)]
    [InlineData("mid1.gain", 400.0, 12f, true)]
    [InlineData("mid2.gain", 2500.0, -12f, false)]
    [InlineData("high.gain", 15000.0, 12f, true)]
    [InlineData("output", 1000.0, 6f, true)]
    public void EQ_各帯域の増減が効く(string key, double freq, float value, bool louder)
    {
        var eq = new EqEffect();
        eq.FindParameter(key)!.Value = value;
        float rms = RmsThrough(eq, freq);
        Assert.Equal(louder, rms > Rms(freq) * 1.5f);
        Assert.Equal(!louder, rms < Rms(freq) / 1.5f);
    }

    [Fact]
    public void EQ_処理中に変えた値は次のブロックから反映_Resetで状態を消す()
    {
        var eq = new EqEffect();
        eq.Prepare(Rate, 2);
        float[] a = TestAudio.Sine(400, Rate, 4800, 2);
        eq.Process(a);   // 変更なし（係数は計算し直さない）
        Assert.Equal(TestAudio.Rms(TestAudio.Sine(400, Rate, 4800, 2)), TestAudio.Rms(a), 3);

        eq.FindParameter("mid1.gain")!.Value = 12;   // 変更あり → 計算し直す
        float[] b = TestAudio.Sine(400, Rate, 4800, 2);
        eq.Process(b);
        Assert.True(TestAudio.Rms(b.AsSpan(4800)) > 0.5f);

        eq.Reset();
        float[] silent = new float[8];
        eq.Process(silent);
        Assert.Equal(0f, TestAudio.Peak(silent));
    }

    // ── フィルター ──

    [Theory]
    [InlineData(0, 200.0, 8000.0)]   // ローパス：低い音は通り、高い音は削られる
    [InlineData(1, 8000.0, 200.0)]   // ハイパス：高い音は通り、低い音は削られる
    [InlineData(2, 1000.0, 8000.0)]  // バンドパス：中心は通り、離れた音は削られる
    public void フィルター_種類ごとに通る音と削る音(int type, double pass, double cut)
    {
        var f1 = new FilterEffect();
        f1.Parameters[0].Value = type;
        Assert.Equal(FilterEffect.TypeLabels[type], f1.Parameters[0].Label);
        Assert.True(RmsThrough(f1, pass) > Rms(pass) * 0.6f);

        var f2 = new FilterEffect();
        f2.Parameters[0].Value = type;
        Assert.True(RmsThrough(f2, cut) < Rms(cut) * 0.3f);
    }

    // 係数を計算し直す条件（種類・周波数・Q のどれかが変わったか）の複数条件網羅
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    public void フィルター_種類周波数Qのどれかが変わると計算し直す(bool type, bool freq, bool q)
    {
        var f = new FilterEffect();
        f.Prepare(Rate, 1);
        float[] warm = TestAudio.Sine(8000, Rate, 4800);
        f.Process(warm);
        if (type)
        {
            f.Parameters[0].Value = 1;   // ハイパスへ
        }

        if (freq)
        {
            f.Parameters[1].Value = 20000;
        }

        if (q)
        {
            f.Parameters[2].Value = 12;
        }

        float[] s = TestAudio.Sine(1500, Rate, 9600);
        f.Process(s);
        float rms = TestAudio.Rms(s.AsSpan(4800));
        bool changed = type || freq || q;
        // 基準（ローパス1kHz、Q0.707）での 1.5kHz の大きさ。どれかが変われば 30% 以上変わる
        var reference = new FilterEffect();
        float baseline = RmsThrough(reference, 1500);
        Assert.Equal(changed, Math.Abs(rms - baseline) > baseline * 0.3f);
    }

    [Fact]
    public void フィルター_ミックス0は素通し_Resetで状態を消す()
    {
        var f = new FilterEffect();
        f.Parameters[3].Value = 0;
        Assert.Equal(Rms(8000), RmsThrough(f, 8000), 3);
        f.Reset();
        float[] silent = new float[4];
        f.Process(silent);
        Assert.Equal(0f, TestAudio.Peak(silent));
    }

    // ── サチュレーション ──

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void サチュレーション_各モードは0で0_大きい入力は1付近に収まる(int mode)
    {
        Assert.Equal(0f, SaturationEffect.Shape(mode, 0), 5);
        Assert.InRange(SaturationEffect.Shape(mode, 100), 0.6f, 1.0001f);
        Assert.InRange(SaturationEffect.Shape(mode, -100), -1.5f, -0.6f);
        Assert.True(SaturationEffect.Shape(mode, 0.1f) > 0);
    }

    [Theory]
    [InlineData(2f, 1f)]       // 1以上は1
    [InlineData(1f, 1f)]       // 境界
    [InlineData(-1f, -1f)]     // 境界
    [InlineData(-2f, -1f)]     // -1以下は-1
    [InlineData(0.5f, 0.6875f)] // 1.5×(0.5-0.125/3)
    public void サチュレーション_トランジスタは3次式(float x, float expected)
    {
        Assert.Equal(expected, SaturationEffect.Shape(2, x), 4);
    }

    [Fact]
    public void サチュレーション_真空管は非対称_ハードは張り付く()
    {
        Assert.NotEqual(-SaturationEffect.Shape(1, 0.8f), SaturationEffect.Shape(1, -0.8f), 3);
        Assert.Equal(1f, SaturationEffect.Shape(3, 5));
        Assert.Equal(-1f, SaturationEffect.Shape(3, -5));
        Assert.Equal(0.3f, SaturationEffect.Shape(3, 0.3f));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void サチュレーション_倍音が増えて音量はおおむね揃う_直流は残らない(int mode)
    {
        var sat = new SaturationEffect();
        sat.Parameters[0].Value = mode;
        sat.Parameters[1].Value = 24;
        sat.Prepare(Rate, 1);
        float[] s = TestAudio.Sine(200, Rate, 48000, 1, 0.9f);
        sat.Process(s);
        Span<float> tail = s.AsSpan(24000);
        Assert.InRange(TestAudio.Peak(tail), 0.5f, 1.6f);
        double mean = 0;
        foreach (float v in tail)
        {
            mean += v;
        }

        Assert.InRange(mean / tail.Length, -0.01, 0.01);
        // 歪み：正弦波なら RMS/Peak=0.707。強く歪ませると矩形に近づき大きくなる
        Assert.True(TestAudio.Rms(tail) / TestAudio.Peak(tail) > 0.75f);
    }

    [Fact]
    public void サチュレーション_トーンを変えると計算し直す_ミックス0と出力()
    {
        var sat = new SaturationEffect();
        Assert.Equal("サチュレーション", sat.Name);
        sat.Parameters[3].Value = 0;   // ミックス0
        sat.Parameters[4].Value = -6;  // 出力
        float rms = RmsThrough(sat, 1000);
        Assert.Equal(Rms(1000) * 0.501f, rms, 2);

        var bright = new SaturationEffect();
        bright.Parameters[1].Value = 0;
        bright.Prepare(Rate, 1);
        bright.Parameters[2].Value = 12;   // 処理の途中でトーンを変える
        float[] s = TestAudio.Sine(10000, Rate, 9600, 1, 0.1f);
        bright.Process(s);
        var flat = new SaturationEffect();
        flat.Parameters[1].Value = 0;
        float[] t = TestAudio.Sine(10000, Rate, 9600, 1, 0.1f);
        flat.Prepare(Rate, 1);
        flat.Process(t);
        flat.Process(t.AsSpan(0, 0));   // トーンが変わらないときは何もしない
        Assert.True(TestAudio.Rms(s.AsSpan(4800)) > TestAudio.Rms(t.AsSpan(4800)) * 2);

        bright.Reset();
        float[] silent = new float[4];
        bright.Process(silent);
        Assert.Equal(0f, TestAudio.Peak(silent));
    }

    // ── フランジャー ──

    [Fact]
    public void フランジャー_インパルスに短い遅延音がつき_フィードバックでくり返す()
    {
        var fl = new FlangerEffect();
        Assert.Equal(0.2, fl.TailSeconds, 3);
        fl.FindParameter("depth")!.Value = 0;   // 遅延 0.5ms 固定
        fl.FindParameter("feedback")!.Value = 90;
        fl.FindParameter("mix")!.Value = 100;
        fl.Prepare(Rate, 2);
        float[] s = new float[2400 * 2];
        s[0] = s[1] = 1;
        fl.Process(s);
        // 0.5ms = 24 サンプル目、48 サンプル目にも音がある
        Assert.True(Math.Abs(s[24 * 2]) > 0.5f);
        Assert.True(Math.Abs(s[48 * 2]) > 0.3f);
        Assert.Equal(0f, s[10 * 2]);
    }

    [Fact]
    public void フランジャー_長く回すと揺れが一周する_ミックス0は素通し_Resetで消える()
    {
        var fl = new FlangerEffect();
        fl.FindParameter("rate")!.Value = 5;
        fl.FindParameter("mix")!.Value = 0;
        fl.Prepare(Rate, 1);
        float[] s = TestAudio.Sine(440, Rate, Rate);   // 1秒＝5周
        float[] copy = (float[])s.Clone();
        fl.Process(s);
        Assert.Equal(copy, s);

        fl.Reset();
        fl.FindParameter("mix")!.Value = 100;
        float[] silent = new float[16];
        fl.Process(silent);
        Assert.Equal(0f, TestAudio.Peak(silent));
    }

    [Fact]
    public void フランジャー_フィードバックが大きくても発散しない()
    {
        var fl = new FlangerEffect();
        fl.FindParameter("feedback")!.Value = -90;
        fl.Prepare(Rate, 1);
        float[] s = TestAudio.Sine(1000, Rate, Rate, 1, 1f);
        fl.Process(s);
        Assert.True(TestAudio.Peak(s) <= 1.0001f);
    }

    // ── フェイザー ──

    [Theory]
    [InlineData(0, 4)]
    [InlineData(1, 6)]
    [InlineData(2, 8)]
    public void フェイザー_段数の選択肢(int index, int stages)
    {
        var ph = new PhaserEffect();
        ph.Parameters[3].Value = index;
        Assert.Equal(stages, ph.StageCount);
        Assert.Equal(PhaserEffect.StageLabels[index], ph.Parameters[3].Label);
    }

    [Fact]
    public void フェイザー_オールパスなのでウェットだけなら音量は変わらず_ミックスで打ち消しが起きる()
    {
        var wetOnly = new PhaserEffect();
        wetOnly.FindParameter("mix")!.Value = 100;
        wetOnly.FindParameter("feedback")!.Value = 0;
        Assert.Equal(Rms(1000, Rate), RmsThrough(wetOnly, 1000, 1, Rate), 2);

        // 揺れを止めて（深さ0＝200Hz）、ドライと混ぜると 200Hz 付近で打ち消しが起きる
        var notch = new PhaserEffect();
        notch.FindParameter("depth")!.Value = 0;
        notch.FindParameter("feedback")!.Value = 0;
        notch.FindParameter("mix")!.Value = 50;
        float rms = RmsThrough(notch, 2000, 2, Rate);
        Assert.NotEqual(Rms(2000, Rate), rms, 2);
    }

    [Fact]
    public void フェイザー_低いサンプリング周波数でも上限を超えない_Resetで消える()
    {
        var ph = new PhaserEffect();
        ph.FindParameter("depth")!.Value = 100;
        ph.FindParameter("rate")!.Value = 5;
        ph.FindParameter("feedback")!.Value = 90;
        ph.Prepare(8000, 1);   // 8000×0.45=3600Hz < 4000Hz なので上限で止まる
        float[] s = TestAudio.Sine(500, 8000, 8000, 1, 1f);
        ph.Process(s);
        Assert.All(s, v => Assert.False(float.IsNaN(v)));
        Assert.True(TestAudio.Peak(s) <= 1.0001f);

        ph.Reset();
        float[] silent = new float[4];
        ph.Process(silent);
        Assert.Equal(0f, TestAudio.Peak(silent));
    }

    // ── トレモロ ──

    [Theory]
    [InlineData(0, 0.0, 0.5)]
    [InlineData(0, 0.25, 1.0)]
    [InlineData(1, 0.25, 0.5)]   // 三角：前半は上り
    [InlineData(1, 0.5, 1.0)]    // 三角：後半の始まり（頂点）
    [InlineData(1, 0.75, 0.5)]   // 三角：後半は下り
    [InlineData(2, 0.25, 1.0)]   // 矩形：上
    [InlineData(2, 0.75, 0.0)]   // 矩形：下
    [InlineData(2, 0.0, 0.5)]    // 矩形：切り替わりは丸める
    public void トレモロ_揺れの形(int shape, double phase, double expected)
    {
        Assert.Equal(expected, TremoloEffect.Lfo(shape, phase), 3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void トレモロ_音量が深さの分だけ下がる(int shape)
    {
        var tr = new TremoloEffect();
        tr.Parameters[2].Value = shape;
        tr.Parameters[1].Value = 100;
        tr.Prepare(Rate, 2);
        float[] s = new float[Rate * 2];
        Array.Fill(s, 1f);
        tr.Process(s);   // 1秒＝5周（位相が一周して戻る）
        Assert.InRange(s.Min(), -0.0001f, 0.05f);
        Assert.InRange(s.Max(), 0.95f, 1.0001f);
        Assert.Equal(s[0], s[1]);   // 左右同じ

        tr.Reset();
        float[] one = { 1f, 1f };
        tr.Process(one);
        Assert.Equal(1 - (float)TremoloEffect.Lfo(shape, 0), one[0], 4);
    }

    [Fact]
    public void トレモロ_深さ0は素通し()
    {
        var tr = new TremoloEffect();
        Assert.Equal(0, tr.TailSeconds);
        tr.Parameters[1].Value = 0;
        Assert.Equal(Rms(440), RmsThrough(tr, 440), 4);
    }
}

/// <summary>EffectFactory のテスト（録音モード側にもあるが、共通部品だけで網羅するためここにも置く）。</summary>
public class EffectFactoryTests
{
    [Fact]
    public void 一覧のすべての種類を作れる_知らない種類はnullまたは例外()
    {
        foreach (EffectTypeInfo type in EffectFactory.Types)
        {
            IEffect e = EffectFactory.Create(type.TypeId);
            Assert.Equal(type.TypeId, e.TypeId);
            Assert.Equal(type.Name, e.Name);
        }

        Assert.Null(EffectFactory.TryCreate("unknown"));
        Assert.Null(EffectFactory.TryCreate(null));
        Assert.Throws<ArgumentException>(() => EffectFactory.Create("unknown"));
    }
}
