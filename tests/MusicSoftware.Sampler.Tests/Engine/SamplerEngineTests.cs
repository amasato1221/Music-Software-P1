using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Tests.Fakes;

namespace MusicSoftware.Sampler.Tests.Engine;

/// <summary>SamplerEngine（サンプラーの音源）のテスト。複合条件は仕様書 3.2 を参照。</summary>
public class SamplerEngineTests
{
    private static PadSound Sound(float value = 1f, bool gate = false, int root = 60, double release = 0, bool loop = false) =>
        new(TestSamples.Constant(48000, value), new SampleRegion(0, 1, 0, 1, loop), root, 1f, gate, 0, release);

    private sealed class FakeKits : IKitSource
    {
        public IReadOnlyList<string> PresetNames => new[] { "キット" };

        public KitSounds? Find(string presetName) =>
            presetName == "キット" ? new KitSounds(new PadSound?[] { Sound(0.5f) }, SamplerPlayStyle.Keyboard, 20) : null;
    }

    [Theory]
    [InlineData(35, -1)]
    [InlineData(36, 0)]
    [InlineData(51, 15)]
    [InlineData(52, -1)]
    public void ノートからパッド(int note, int pad)
    {
        Assert.Equal(pad, SamplerEngine.PadOfNote(note));
    }

    [Fact]
    public void 形式は48kHzステレオ_音色なし()
    {
        using var engine = new SamplerEngine();
        Assert.Equal(48000, engine.WaveFormat.SampleRate);
        Assert.Equal(2, engine.WaveFormat.Channels);
        Assert.Empty(engine.PresetNames);
        Assert.Equal(string.Empty, engine.PresetName);
        Assert.Equal(SamplerPlayStyle.Pads, engine.Style);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(16)]
    public void パッド番号が範囲外なら例外_取り出しはnull(int pad)
    {
        using var engine = new SamplerEngine();
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.SetPad(pad, null));
        Assert.Null(engine.GetPad(pad));
    }

    [Fact]
    public void パッドで鳴らす_空のパッドと範囲外のノートは鳴らない()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, Sound());
        Assert.Same(engine.GetPad(0), engine.GetPad(0));
        var triggered = new List<int>();
        engine.PadTriggered += (_, p) => triggered.Add(p);

        engine.NoteOn(37, 1f);   // パッド 2 は空
        engine.NoteOn(80, 1f);   // パッドの範囲外
        Assert.Equal(0, engine.ActiveVoiceCount);

        engine.NoteOn(36, 1f);
        Assert.Equal(1, engine.ActiveVoiceCount);
        Assert.Equal(new[] { 0 }, triggered);
        float[] output = TestSamples.Render(engine, 4);
        Assert.Equal(1f, output[0], 4);
    }

    [Fact]
    public void 強さ0と破棄後は鳴らない()
    {
        var engine = new SamplerEngine();
        engine.SetPad(0, Sound());
        engine.NoteOn(36, 0f);
        Assert.Equal(0, engine.ActiveVoiceCount);
        engine.Dispose();
        engine.NoteOn(36, 1f);
        Assert.Equal(0, engine.ActiveVoiceCount);
        Assert.All(TestSamples.Render(engine, 4), v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 鍵盤では選んだパッドの音を高さを変えて鳴らす()
    {
        using var engine = new SamplerEngine { Style = SamplerPlayStyle.Keyboard, KeyboardPad = 3 };
        var ramp = new PadSound(TestSamples.Ramp(100, 0.01f), SampleRegion.Full, 60, 1f, true, 0, 0);
        engine.SetPad(3, ramp);
        engine.NoteOn(72, 1f);
        float[] output = TestSamples.Render(engine, 2);
        Assert.Equal(0.02f, output[2], 4);   // 2倍の速さ
    }

    [Fact]
    public void 鍵盤のパッド番号は丸める()
    {
        using var engine = new SamplerEngine { KeyboardPad = 99 };
        Assert.Equal(15, engine.KeyboardPad);
        engine.KeyboardPad = -3;
        Assert.Equal(0, engine.KeyboardPad);
    }

    [Fact]
    public void 同じノートを続けて押すと前の音を短く止める()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, Sound());
        engine.NoteOn(36, 1f);
        engine.NoteOn(36, 1f);
        Assert.Equal(2, engine.ActiveVoiceCount);
        TestSamples.Render(engine, 480);
        Assert.Equal(1, engine.ActiveVoiceCount);
    }

    [Fact]
    public void 同時発音数を超えたら一番古い音を止める()
    {
        using var engine = new SamplerEngine { Style = SamplerPlayStyle.Keyboard };
        engine.SetPad(0, Sound());
        for (int i = 0; i < SamplerEngine.MaxVoices + 3; i++)
        {
            engine.NoteOn(20 + i, 1f);
        }

        Assert.Equal(SamplerEngine.MaxVoices, engine.ActiveVoiceCount);
    }

    [Fact]
    public void 離したら_Gateとループは止まり_ワンショットは鳴り続ける()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, Sound(gate: true));
        engine.SetPad(1, Sound(gate: false));
        engine.SetPad(2, Sound(gate: false, loop: true));
        engine.NoteOn(36, 1f);
        engine.NoteOn(37, 1f);
        engine.NoteOn(38, 1f);
        engine.NoteOff(36);
        engine.NoteOff(37);
        engine.NoteOff(38);
        engine.NoteOff(36);  // 余韻中にもう一度離しても変わらない
        engine.NoteOff(50);  // 鳴っていないノート
        TestSamples.Render(engine, 10);
        Assert.Equal(1, engine.ActiveVoiceCount);
    }

    [Fact]
    public void サステイン中は離しても止めず_ペダルを離すと止める()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, Sound(gate: true));
        engine.SetPad(1, Sound(gate: true));
        engine.SetControl(64, 1f);
        engine.SetControl(64, 1f);   // 押したまま（何も起きない）
        engine.NoteOn(36, 1f);
        engine.NoteOn(37, 1f);
        engine.NoteOff(36);
        TestSamples.Render(engine, 10);
        Assert.Equal(2, engine.ActiveVoiceCount);

        engine.SetControl(64, 0f);
        TestSamples.Render(engine, 10);
        Assert.Equal(1, engine.ActiveVoiceCount);   // 押したままの 37 は残る
    }

    [Fact]
    public void すべて止める_サステインも解除()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, Sound(gate: true));
        engine.SetControl(64, 1f);
        engine.NoteOn(36, 1f);
        engine.AllNotesOff();
        TestSamples.Render(engine, 480);
        Assert.Equal(0, engine.ActiveVoiceCount);

        engine.NoteOn(36, 1f);
        engine.NoteOff(36);
        TestSamples.Render(engine, 10);
        Assert.Equal(0, engine.ActiveVoiceCount);
    }

    [Fact]
    public void 音量とパン_モジュレーションは無視()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, Sound(0.5f));
        engine.SetControl(7, 0.5f);
        engine.SetControl(10, 1f);    // 右いっぱい
        engine.SetControl(1, 1f);     // 使わない
        engine.NoteOn(36, 1f);
        float[] output = TestSamples.Render(engine, 1);
        Assert.Equal(0f, output[0], 4);
        Assert.Equal(0.25f, output[1], 4);
    }

    [Fact]
    public void 数値でない値は安全な値にする()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, Sound(0.5f));
        engine.SetControl(7, float.NaN);   // 音量 0
        engine.SetPitchBend(float.NaN);
        engine.NoteOn(36, 1f);
        Assert.Equal(0f, TestSamples.Render(engine, 1)[0]);
    }

    [Fact]
    public void ピッチベンドで速さが変わる_範囲は丸める()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, new PadSound(TestSamples.Ramp(100, 0.01f), SampleRegion.Full, 60, 1f, false, 0, 0));
        engine.SetPitchBend(100f);   // +24 に丸める → 4 倍
        engine.NoteOn(36, 1f);
        float[] output = TestSamples.Render(engine, 2);
        Assert.Equal(0.04f, output[2], 4);
    }

    [Fact]
    public void 音色の読み込み_キットなし_不明_見つかった()
    {
        using var none = new SamplerEngine();
        none.LoadPreset("キット");
        Assert.Equal(string.Empty, none.PresetName);

        using var engine = new SamplerEngine(new FakeKits());
        Assert.Equal(new[] { "キット" }, engine.PresetNames);
        engine.LoadPreset("ない");
        engine.LoadPreset(null!);
        Assert.Equal(string.Empty, engine.PresetName);

        engine.LoadPreset("キット");
        Assert.Equal("キット", engine.PresetName);
        Assert.Equal(SamplerPlayStyle.Keyboard, engine.Style);
        Assert.Equal(15, engine.KeyboardPad);
        Assert.NotNull(engine.GetPad(0));
        Assert.Null(engine.GetPad(1));
    }

    [Fact]
    public void キットの適用_null名は空文字_nullキットは例外()
    {
        using var engine = new SamplerEngine();
        engine.ApplyKit(new KitSounds(Array.Empty<PadSound?>(), SamplerPlayStyle.Pads, 0), null!);
        Assert.Equal(string.Empty, engine.PresetName);
        Assert.Throws<ArgumentNullException>(() => engine.ApplyKit(null!, "x"));
    }

    [Fact]
    public void 読み出しは長さをそのまま返す_奇数長でも落ちない()
    {
        using var engine = new SamplerEngine();
        var buffer = new float[5];
        Assert.Equal(5, engine.Read(buffer));
    }

    // ===== Issue #188：パッドごとのパン・音程・同時に鳴らさない組・逆再生（仕様書 3.8） =====

    [Theory]
    [InlineData(0f, 1f, 1f)]
    [InlineData(-1f, 1f, 0f)]
    [InlineData(1f, 0f, 1f)]
    [InlineData(-0.5f, 1f, 0.5f)]
    [InlineData(float.NaN, 1f, 1f)]     // 数でない値は中央
    [InlineData(5f, 0f, 1f)]            // 範囲外は丸める
    public void パッドのパンで左右の大きさが変わる(float pan, float left, float right)
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, Sound() with { Pan = pan });
        engine.NoteOn(36, 1f);
        float[] output = TestSamples.Render(engine, 1);
        Assert.Equal(left, output[0], 4);
        Assert.Equal(right, output[1], 4);
    }

    [Fact]
    public void パッドの音程は_パッドでも鍵盤でも元の高さにずれを足す()
    {
        using var engine = new SamplerEngine();
        var ramp = new PadSound(TestSamples.Ramp(100, 0.01f), SampleRegion.Full, 60, 1f, true, 0, 0) { Detune = 12 };
        engine.SetPad(0, ramp);
        engine.NoteOn(36, 1f);
        Assert.Equal(0.02f, TestSamples.Render(engine, 2)[2], 4);    // 1オクターブ上＝2倍の速さ

        using var keys = new SamplerEngine { Style = SamplerPlayStyle.Keyboard, KeyboardPad = 0 };
        keys.SetPad(0, ramp with { Detune = -12 });
        keys.NoteOn(72, 1f);                                         // +12 と -12 で元の速さ
        Assert.Equal(0.01f, TestSamples.Render(keys, 2)[2], 4);
    }

    [Fact]
    public void 逆再生は範囲の後ろから鳴らす()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, new PadSound(TestSamples.Ramp(100, 0.01f), SampleRegion.Full, 60, 1f, false, 0, 0) { Reverse = true });
        engine.SetPad(1, new PadSound(TestSamples.Ramp(100, 0.01f), new SampleRegion(0.1, 0.5, 0.1, 0.5, false), 60, 1f, false, 0, 0) { Reverse = true });
        engine.NoteOn(36, 1f);
        float[] full = TestSamples.Render(engine, 3);
        Assert.Equal(0.99f, full[0], 4);
        Assert.Equal(0.98f, full[2], 4);
        Assert.Equal(0.97f, full[4], 4);

        engine.AllNotesOff();
        TestSamples.Render(engine, 1000);
        engine.NoteOn(37, 1f);
        float[] part = TestSamples.Render(engine, 41);
        Assert.Equal(0.49f, part[0], 4);       // 終わりの位置（フレーム 50）の手前から
        Assert.Equal(0.10f, part[78], 4);      // 始まりの位置（フレーム 10）まで鳴らす
        Assert.Equal(0f, part[80], 4);         // そこで終わる
    }

    [Fact]
    public void 逆再生のループは範囲の中を後ろ向きにくり返す()
    {
        using var engine = new SamplerEngine();
        engine.SetPad(0, new PadSound(TestSamples.Ramp(100, 0.01f), new SampleRegion(0, 1, 0.2, 0.4, true), 60, 1f, false, 0, 0) { Reverse = true });
        engine.NoteOn(36, 1f);
        float[] output = TestSamples.Render(engine, 400);
        Assert.Equal(0.99f, output[0], 4);
        Assert.Equal(1, engine.ActiveVoiceCount);   // ループなので鳴り続ける
        for (int f = 200; f < 400; f++)
        {
            // ループの間（元の位置 20～40 の前後）だけをくり返す
            Assert.InRange(output[f * 2], 0.19f, 0.40f);
        }
    }

    // 判定 パッドの鳴らし方 && 組あり && 同じ組（同じノートは先に止める）。MCC は仕様書 3.8
    [Theory]
    [InlineData(SamplerPlayStyle.Pads, 1, 1, 1)]       // (真,真,真) 前の音を止める
    [InlineData(SamplerPlayStyle.Pads, 1, 2, 2)]       // (真,真,偽) 別の組は止めない
    [InlineData(SamplerPlayStyle.Pads, 0, 0, 2)]       // (真,偽,－) 組なしは止めない
    [InlineData(SamplerPlayStyle.Keyboard, 1, 1, 2)]   // (偽,－,－) 鍵盤は和音で弾くので止めない
    public void 同時に鳴らさない組は同じ組の別のパッドの音を止める(SamplerPlayStyle style, int firstGroup, int secondGroup, int voices)
    {
        using var engine = new SamplerEngine { Style = style, KeyboardPad = 0 };
        engine.SetPad(0, Sound() with { ChokeGroup = firstGroup });
        engine.SetPad(1, Sound() with { ChokeGroup = secondGroup });
        if (style == SamplerPlayStyle.Pads)
        {
            engine.NoteOn(36, 1f);
            engine.NoteOn(37, 1f);
        }
        else
        {
            // 鍵盤ではパッド 1 の音を2つの高さで鳴らす（どちらも同じ組）
            engine.NoteOn(60, 1f);
            engine.NoteOn(64, 1f);
        }

        TestSamples.Render(engine, 1000);
        Assert.Equal(voices, engine.ActiveVoiceCount);
    }
}
