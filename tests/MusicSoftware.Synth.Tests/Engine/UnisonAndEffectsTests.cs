using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Tests.Engine;

/// <summary>
/// ユニゾンと内蔵エフェクト（Issue #187）のテスト。
/// 複合条件の表はテスト仕様書（シンセ）の M-27・M-28・M-29。
/// </summary>
public sealed class UnisonAndEffectsTests : IDisposable
{
    private const int Rate = 48000;
    private static readonly Modulation NoMod = new(0, 0, 1f);
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private static SynthPatch Fast() => new()
    {
        AmpAttack = 0.001, AmpDecay = 0.001, AmpSustain = 1, AmpRelease = 0.001,
    };

    private static float[] Render(SynthEngine e, int frames = 2400)
    {
        var buffer = new float[frames * 2];
        e.Read(buffer);
        return buffer;
    }

    private static float Peak(float[] b) => b.Max(Math.Abs);

    /// <summary>左右の差のいちばん大きい値</summary>
    private static float MaxStereoDifference(float[] b)
    {
        float max = 0;
        for (int i = 0; i + 1 < b.Length; i += 2)
        {
            max = Math.Max(max, Math.Abs(b[i] - b[i + 1]));
        }

        return max;
    }

    // ---- 音色（SynthPatch）----

    [Fact]
    public void 音色_既定はユニゾン1_エフェクトはすべて使わない()
    {
        var p = new SynthPatch();
        Assert.Equal(2, SynthPatch.CurrentVersion);
        Assert.Equal(1, p.UnisonVoices);
        Assert.Equal(20, p.UnisonDetune);
        Assert.Equal(0.5, p.UnisonSpread);
        Assert.False(p.ChorusEnabled);
        Assert.False(p.DelayEnabled);
        Assert.False(p.ReverbEnabled);
        Assert.Equal((1, 3, 50), (p.ChorusRate, p.ChorusDepth, p.ChorusMix));
        Assert.Equal((350, 35, 30), (p.DelayTime, p.DelayFeedback, p.DelayMix));
        Assert.Equal((50, 1.5, 25), (p.ReverbSize, p.ReverbDecay, p.ReverbMix));
    }

    [Fact]
    public void 音色_範囲より小さい値は最小値に丸める()
    {
        var p = new SynthPatch
        {
            UnisonVoices = 0, UnisonDetune = -1, UnisonSpread = -1,
            ChorusRate = 0, ChorusDepth = -1, ChorusMix = -1,
            DelayTime = 0, DelayFeedback = -1, DelayMix = -1,
            ReverbSize = -1, ReverbDecay = 0, ReverbMix = -1,
        }.Normalize();
        Assert.Equal(1, p.UnisonVoices);
        Assert.Equal((0, 0), (p.UnisonDetune, p.UnisonSpread));
        Assert.Equal((0.1, 0, 0), (p.ChorusRate, p.ChorusDepth, p.ChorusMix));
        Assert.Equal((1, 0, 0), (p.DelayTime, p.DelayFeedback, p.DelayMix));
        Assert.Equal((0, 0.1, 0), (p.ReverbSize, p.ReverbDecay, p.ReverbMix));
    }

    [Fact]
    public void 音色_範囲より大きい値は最大値に丸める()
    {
        var p = new SynthPatch
        {
            UnisonVoices = 9, UnisonDetune = 101, UnisonSpread = 2,
            ChorusRate = 6, ChorusDepth = 11, ChorusMix = 101,
            DelayTime = 2001, DelayFeedback = 96, DelayMix = 101,
            ReverbSize = 101, ReverbDecay = 11, ReverbMix = 101,
        }.Normalize();
        Assert.Equal(SynthPatch.MaxUnisonVoices, p.UnisonVoices);
        Assert.Equal((100, 1), (p.UnisonDetune, p.UnisonSpread));
        Assert.Equal((5, 10, 100), (p.ChorusRate, p.ChorusDepth, p.ChorusMix));
        Assert.Equal((2000, 95, 100), (p.DelayTime, p.DelayFeedback, p.DelayMix));
        Assert.Equal((100, 10, 100), (p.ReverbSize, p.ReverbDecay, p.ReverbMix));
    }

    [Fact]
    public void 音色_数でない値は既定値にする()
    {
        var p = new SynthPatch
        {
            UnisonDetune = double.NaN, UnisonSpread = double.NaN,
            ChorusRate = double.NaN, ChorusDepth = double.NaN, ChorusMix = double.NaN,
            DelayTime = double.NaN, DelayFeedback = double.NaN, DelayMix = double.NaN,
            ReverbSize = double.NaN, ReverbDecay = double.NaN, ReverbMix = double.NaN,
        }.Normalize();
        var d = new SynthPatch();
        Assert.Equal((d.UnisonDetune, d.UnisonSpread), (p.UnisonDetune, p.UnisonSpread));
        Assert.Equal((d.ChorusRate, d.ChorusDepth, d.ChorusMix), (p.ChorusRate, p.ChorusDepth, p.ChorusMix));
        Assert.Equal((d.DelayTime, d.DelayFeedback, d.DelayMix), (p.DelayTime, p.DelayFeedback, p.DelayMix));
        Assert.Equal((d.ReverbSize, d.ReverbDecay, d.ReverbMix), (p.ReverbSize, p.ReverbDecay, p.ReverbMix));
    }

    [Fact]
    public void JSON_版1のファイルはユニゾン1_エフェクトなしで読み_版2になる()
    {
        const string json = """{ "version": 1, "filterCutoff": 500 }""";
        SynthPatch? p = PatchSerializer.FromJson(json);
        Assert.NotNull(p);
        Assert.Equal(500, p!.FilterCutoff);
        Assert.Equal(1, p.UnisonVoices);
        Assert.False(p.ChorusEnabled || p.DelayEnabled || p.ReverbEnabled);
        Assert.Equal(2, p.Version);
    }

    [Fact]
    public void JSON_ユニゾンとエフェクトを書いて読むと元に戻る()
    {
        var p = new SynthPatch
        {
            UnisonVoices = 5, UnisonDetune = 33, UnisonSpread = 0.8,
            ChorusEnabled = true, ChorusRate = 2, ChorusDepth = 4, ChorusMix = 60,
            DelayEnabled = true, DelayTime = 500, DelayFeedback = 40, DelayMix = 20,
            ReverbEnabled = true, ReverbSize = 70, ReverbDecay = 3, ReverbMix = 35,
        };
        string json = PatchSerializer.ToJson(p);
        Assert.Contains("\"unisonVoices\": 5", json);
        Assert.Contains("\"reverbEnabled\": true", json);
        SynthPatch back = PatchSerializer.FromJson(json)!;
        Assert.Equal((5, 33, 0.8), (back.UnisonVoices, back.UnisonDetune, back.UnisonSpread));
        Assert.Equal((true, 2.0, 4.0, 60.0), (back.ChorusEnabled, back.ChorusRate, back.ChorusDepth, back.ChorusMix));
        Assert.Equal((true, 500.0, 40.0, 20.0), (back.DelayEnabled, back.DelayTime, back.DelayFeedback, back.DelayMix));
        Assert.Equal((true, 70.0, 3.0, 35.0), (back.ReverbEnabled, back.ReverbSize, back.ReverbDecay, back.ReverbMix));
    }

    [Fact]
    public void 内蔵の音色はユニゾン1_エフェクトなしのまま()
    {
        var repo = new PresetRepository(_dir.Path);
        foreach (string name in BuiltInPresets.Names)
        {
            SynthPatch p = repo.Find(name)!;
            Assert.Equal(1, p.UnisonVoices);
            Assert.False(p.ChorusEnabled || p.DelayEnabled || p.ReverbEnabled, name);
        }
    }

    // ---- オシレーター ----

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.25, 0.25)]
    [InlineData(1.25, 0.25)]
    [InlineData(-0.25, 0.75)]
    public void オシレーター_位相の指定は0から1に収める(double phase, double expected)
    {
        var o = new Oscillator();
        o.Reset(phase);
        Assert.Equal(expected, o.Phase, 9);
    }

    [Fact]
    public void ユニゾン_始めの位相は1つ目が0で_ほかはずれる()
    {
        Assert.Equal(0, Voice.StartPhase(0));
        var phases = Enumerable.Range(0, SynthPatch.MaxUnisonVoices).Select(Voice.StartPhase).ToArray();
        Assert.Equal(phases.Length, phases.Distinct().Count());
        Assert.All(phases, p => Assert.InRange(p, 0, 1));
    }

    // ---- ボイス（ユニゾン）----

    // 左右別に作る条件「重ね数＞1 かつ 広がり＞0」の複数条件網羅（表 M-27）
    [Theory]
    [InlineData(3, 0.5, true)]   // 真・真
    [InlineData(3, 0.0, false)]  // 真・偽
    [InlineData(1, 0.5, false)]  // 偽・真
    [InlineData(1, 0.0, false)]  // 偽・偽
    public void ユニゾン_左右別に作るのは重ねて広げたときだけ(int voices, double spread, bool stereo)
    {
        var v = new Voice(0);
        v.ApplyPatch(new SynthPatch { UnisonVoices = voices, UnisonSpread = spread }, Rate);
        Assert.Equal(voices, v.UnisonCount);
        Assert.Equal(stereo, v.IsStereo);
    }

    [Theory]
    [InlineData(1, 0.0)]
    [InlineData(3, 0.0)]
    public void ユニゾン_広げないときは左右が同じ音(int voices, double spread)
    {
        SynthPatch p = Fast();
        p.UnisonVoices = voices;
        p.UnisonSpread = spread;
        var v = new Voice(0);
        v.Start(60, 1f, 1, null, true, p, Rate);
        float peak = 0;
        for (int i = 0; i < 2000; i++)
        {
            (float l, float r) = v.Render(p, NoMod, Rate);
            Assert.Equal(l, r);
            peak = Math.Max(peak, Math.Abs(l));
        }

        Assert.True(peak > 0.01f);
    }

    [Fact]
    public void ユニゾン_広げると左右で違う音になる()
    {
        SynthPatch p = Fast();
        p.UnisonVoices = 4;
        p.UnisonSpread = 1;
        p.UnisonDetune = 50;
        var v = new Voice(0);
        v.Start(60, 1f, 1, null, true, p, Rate);
        float maxDiff = 0;
        for (int i = 0; i < 4800; i++)
        {
            (float l, float r) = v.Render(p, NoMod, Rate);
            maxDiff = Math.Max(maxDiff, Math.Abs(l - r));
        }

        Assert.True(maxDiff > 0.01f);
    }

    [Fact]
    public void ユニゾン_1音だけのときはこれまでと同じ音()
    {
        // 重ね数1では、1組のオシレーターを位相0から鳴らした値とそのまま一致する
        SynthPatch p = Fast();
        p.FilterCutoff = 20000;
        p.FilterResonance = 0;
        var v = new Voice(0);
        v.Start(69, 1f, 1, null, true, p, Rate);
        var reference = new Voice(0);
        reference.Start(69, 1f, 1, null, true, p.Clone(), Rate);
        for (int i = 0; i < 500; i++)
        {
            Assert.Equal(reference.Render(p, NoMod, Rate), v.Render(p, NoMod, Rate));
        }
    }

    // 鳴っている途中で重ね数を変える条件「数が変わる かつ 鳴っている」（表 M-28）
    [Fact]
    public void ユニゾン_鳴っている途中で増やすと増えた分も鳴る()
    {
        SynthPatch p = Fast();
        var v = new Voice(0);
        v.Start(60, 1f, 1, null, true, p, Rate);
        for (int i = 0; i < 100; i++)
        {
            v.Render(p, NoMod, Rate);
        }

        SynthPatch more = p.Clone();
        more.UnisonVoices = 4;
        v.ApplyPatch(more, Rate);           // 真・真：増えた分の位相を決め直す
        Assert.Equal(4, v.UnisonCount);
        v.ApplyPatch(more, Rate);           // 偽・真：数が同じなら何もしない
        Assert.Equal(4, v.UnisonCount);
        float peak = 0;
        for (int i = 0; i < 2000; i++)
        {
            peak = Math.Max(peak, Math.Abs(v.Render(more, NoMod, Rate).Left));
        }

        Assert.True(peak > 0.01f);

        var idle = new Voice(1);
        idle.ApplyPatch(more, Rate);        // 真・偽：鳴っていなければ数だけ変える
        Assert.Equal(4, idle.UnisonCount);
        Assert.False(idle.IsActive);
    }

    [Fact]
    public void ユニゾン_重ねても音が大きくなりすぎない()
    {
        static float PeakOf(int voices)
        {
            SynthPatch p = Fast();
            p.UnisonVoices = voices;
            p.UnisonSpread = 0;
            p.FilterCutoff = 20000;
            var v = new Voice(0);
            v.Start(60, 1f, 1, null, true, p, Rate);
            float peak = 0;
            for (int i = 0; i < 9600; i++)
            {
                peak = Math.Max(peak, Math.Abs(v.Render(p, NoMod, Rate).Left));
            }

            return peak;
        }

        float one = PeakOf(1);
        float eight = PeakOf(8);
        Assert.True(eight < one * 3.5f, $"1音 {one} / 8音 {eight}");
        Assert.True(eight > one * 0.3f, $"1音 {one} / 8音 {eight}");
    }

    // ---- エフェクト ----

    [Fact]
    public void エフェクト_作った直後はすべて使わない_左右2チャンネルで用意済み()
    {
        var fx = new SynthEffects(Rate);
        Assert.False(fx.Chorus.Enabled);
        Assert.False(fx.Delay.Enabled);
        Assert.False(fx.Reverb.Enabled);
        Assert.Equal((Rate, 2), (fx.Delay.SampleRate, fx.Delay.Channels));
        float[] samples = { 0.5f, -0.5f, 0.25f, -0.25f };
        fx.Process(samples);
        Assert.Equal(new[] { 0.5f, -0.5f, 0.25f, -0.25f }, samples);
        Assert.Throws<ArgumentNullException>(() => fx.Apply(null!));
    }

    [Fact]
    public void エフェクト_音色の値をそれぞれのつまみへ写す()
    {
        var fx = new SynthEffects(Rate);
        fx.Apply(new SynthPatch
        {
            ChorusEnabled = true, ChorusRate = 2, ChorusDepth = 4, ChorusMix = 60,
            DelayEnabled = false, DelayTime = 500, DelayFeedback = 40, DelayMix = 20,
            ReverbEnabled = true, ReverbSize = 70, ReverbDecay = 3, ReverbMix = 35,
        });
        Assert.True(fx.Chorus.Enabled);
        Assert.False(fx.Delay.Enabled);
        Assert.True(fx.Reverb.Enabled);
        Assert.Equal(new[] { 2f, 4f, 60f }, fx.Chorus.Parameters.Select(x => x.Value));
        Assert.Equal(new[] { 500f, 40f, 20f }, fx.Delay.Parameters.Select(x => x.Value));
        Assert.Equal(new[] { 70f, 3f, 35f }, fx.Reverb.Parameters.Select(x => x.Value));
    }

    /// <summary>ディレイに音を入れてから、無音を流したときに残りが聞こえるか。</summary>
    private static float DelayResidual(SynthEffects fx)
    {
        var silence = new float[Rate];
        fx.Process(silence);
        return Peak(silence);
    }

    private static void FeedImpulse(SynthEffects fx)
    {
        var impulse = new float[200];
        impulse[0] = 1;
        impulse[1] = 1;
        fx.Process(impulse);
    }

    // 内部を消す条件「使う かつ 今は使っていない」の複数条件網羅（表 M-29）
    [Fact]
    public void エフェクト_使わない状態から使う状態に変わったときだけ前の残りを消す()
    {
        var on = new SynthPatch { DelayEnabled = true, DelayTime = 100, DelayFeedback = 50, DelayMix = 100 };
        var off = on.Clone();
        off.DelayEnabled = false;

        // 真・真：使っていない → 使う で消す（止める前に入れた音が残らない）
        var fx = new SynthEffects(Rate);
        fx.Apply(on);
        FeedImpulse(fx);
        fx.Apply(off);
        fx.Apply(on);
        Assert.Equal(0f, DelayResidual(fx));

        // 真・偽：使ったまま値を変えても消さない（やまびこが続く）
        fx = new SynthEffects(Rate);
        fx.Apply(on);
        FeedImpulse(fx);
        fx.Apply(on);
        Assert.True(DelayResidual(fx) > 0.01f);

        // 偽・偽：使う → 使わない は素通し（消さないが鳴らさない）
        fx = new SynthEffects(Rate);
        fx.Apply(on);
        FeedImpulse(fx);
        fx.Apply(off);
        Assert.Equal(0f, DelayResidual(fx));

        // 偽・真：使わないまま → 何もしない
        fx = new SynthEffects(Rate);
        fx.Apply(off);
        Assert.False(fx.Delay.Enabled);
        Assert.Equal(0f, DelayResidual(fx));
    }

    [Fact]
    public void エフェクト_Resetで残りを消す()
    {
        var fx = new SynthEffects(Rate);
        fx.Apply(new SynthPatch { DelayEnabled = true, DelayTime = 100, DelayFeedback = 50, DelayMix = 100, ReverbEnabled = true, ChorusEnabled = true });
        FeedImpulse(fx);
        fx.Reset();
        Assert.Equal(0f, DelayResidual(fx));
    }

    // ---- 音源（SynthEngine）----

    [Fact]
    public void 音源_既定の音色は左右が同じ()
    {
        var e = new SynthEngine();
        e.SetPatch(Fast());
        e.NoteOn(60, 1f);
        float[] b = Render(e);
        Assert.True(Peak(b) > 0.01f);
        Assert.Equal(0f, MaxStereoDifference(b));
    }

    [Fact]
    public void 音源_ユニゾンを広げると左右で違う音になる()
    {
        var e = new SynthEngine();
        SynthPatch p = Fast();
        p.UnisonVoices = 6;
        p.UnisonSpread = 1;
        p.UnisonDetune = 40;
        e.SetPatch(p);
        e.NoteOn(60, 1f);
        float[] b = Render(e, 4800);
        Assert.True(MaxStereoDifference(b) > 0.01f);
    }

    [Fact]
    public void 音源_リバーブを使うと鍵盤を離したあとも残響が続く()
    {
        static float TailPeak(bool reverb)
        {
            var e = new SynthEngine();
            SynthPatch p = Fast();
            p.ReverbEnabled = reverb;
            p.ReverbMix = 50;
            p.ReverbDecay = 3;
            e.SetPatch(p);
            e.NoteOn(60, 1f);
            Render(e, 2400);
            e.NoteOff(60);
            Render(e, 2400);              // リリース（1ms）が終わる
            Assert.Equal(0, e.ActiveVoiceCount);
            return Peak(Render(e, 2400));
        }

        Assert.Equal(0f, TailPeak(reverb: false));
        Assert.True(TailPeak(reverb: true) > 0.0005f);
    }

    [Fact]
    public void 音源_すべての音を止めると残響も消える()
    {
        var e = new SynthEngine();
        SynthPatch p = Fast();
        p.DelayEnabled = true;
        p.DelayTime = 50;
        p.DelayFeedback = 80;
        p.DelayMix = 100;
        e.SetPatch(p);
        e.NoteOn(60, 1f);
        Render(e, 2400);
        e.AllNotesOff();
        Assert.Equal(0f, Peak(Render(e, 4800)));
        Assert.Equal(new[] { true }, new[] { e.Effects.Delay.Enabled });
    }

    [Fact]
    public void 音源_音色を変えるとエフェクトに写る()
    {
        var e = new SynthEngine();
        e.SetPatch(new SynthPatch { ChorusEnabled = true, ChorusMix = 70 });
        Render(e, 1);
        Assert.True(e.Effects.Chorus.Enabled);
        Assert.Equal(70f, e.Effects.Chorus.Parameters[2].Value);
    }

    // ---- 画面の ViewModel ----

    [Fact]
    public void 画面_ユニゾンとエフェクトの値を変えると音色に入り_元に戻せる()
    {
        var s = new FakeServices();
        var engine = new SynthEngine();
        var vm = new SynthViewModel(engine, new PresetRepository(_dir.Path), s.Dialogs, s.Status, s.Dispatcher, s.MidiInput, null);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, a) => changed.Add(a.PropertyName);

        vm.UnisonVoices = 3;
        vm.UnisonDetune = 30;
        vm.UnisonSpread = 0.7;
        vm.ChorusEnabled = true;
        vm.ChorusRate = 2;
        vm.ChorusDepth = 5;
        vm.ChorusMix = 40;
        vm.DelayEnabled = true;
        vm.DelayTime = 250;
        vm.DelayFeedback = 45;
        vm.DelayMix = 25;
        vm.ReverbEnabled = true;
        vm.ReverbSize = 60;
        vm.ReverbDecay = 2.5;
        vm.ReverbMix = 30;

        SynthPatch p = vm.CurrentPatch;
        Assert.Equal((3, 30, 0.7), (p.UnisonVoices, p.UnisonDetune, p.UnisonSpread));
        Assert.Equal((true, 2.0, 5.0, 40.0), (p.ChorusEnabled, p.ChorusRate, p.ChorusDepth, p.ChorusMix));
        Assert.Equal((true, 250.0, 45.0, 25.0), (p.DelayEnabled, p.DelayTime, p.DelayFeedback, p.DelayMix));
        Assert.Equal((true, 60.0, 2.5, 30.0), (p.ReverbEnabled, p.ReverbSize, p.ReverbDecay, p.ReverbMix));
        Assert.Equal((3, 30, 0.7), (vm.UnisonVoices, vm.UnisonDetune, vm.UnisonSpread));
        Assert.Equal((true, 2.0, 5.0, 40.0), (vm.ChorusEnabled, vm.ChorusRate, vm.ChorusDepth, vm.ChorusMix));
        Assert.Equal((true, 250.0, 45.0, 25.0), (vm.DelayEnabled, vm.DelayTime, vm.DelayFeedback, vm.DelayMix));
        Assert.Equal((true, 60.0, 2.5, 30.0), (vm.ReverbEnabled, vm.ReverbSize, vm.ReverbDecay, vm.ReverbMix));
        Assert.True(vm.IsModified);
        Assert.Contains(nameof(SynthViewModel.UnisonVoices), changed);
        Assert.Contains(nameof(SynthViewModel.ReverbMix), changed);

        engine.Read(new float[2]);
        Assert.Equal(3, engine.CurrentPatch.UnisonVoices);
        Assert.True(engine.Effects.Reverb.Enabled);

        // 範囲外は丸めて入る
        vm.UnisonVoices = 20;
        Assert.Equal(SynthPatch.MaxUnisonVoices, vm.UnisonVoices);

        vm.History.Undo();
        Assert.Equal(3, vm.UnisonVoices);
        while (vm.History.CanUndo)
        {
            vm.History.Undo();
        }

        Assert.Equal(1, vm.UnisonVoices);
        Assert.False(vm.ReverbEnabled);
        Assert.False(vm.IsModified);
    }
}
