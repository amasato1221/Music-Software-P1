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
}
