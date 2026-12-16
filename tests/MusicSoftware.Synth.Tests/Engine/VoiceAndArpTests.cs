using MusicSoftware.Synth.Engine;

namespace MusicSoftware.Synth.Tests.Engine;

/// <summary>ボイスとアルペジエーターのテスト。</summary>
public class VoiceAndArpTests
{
    private const int Rate = 48000;
    private static readonly Modulation NoMod = new(0, 0, 1f);

    private static float RenderPeak(Voice v, SynthPatch p, int count, Modulation? mod = null)
    {
        float peak = 0;
        Modulation m = mod ?? NoMod;
        for (int i = 0; i < count; i++)
        {
            peak = Math.Max(peak, Math.Abs(v.Render(p, m, Rate).Left));
        }

        return peak;
    }

    // ---- Voice ----

    [Fact]
    public void ボイス_鳴っていなければ0()
    {
        var v = new Voice(0);
        Assert.False(v.IsActive);
        Assert.Equal((0f, 0f), v.Render(new SynthPatch(), NoMod, Rate));
    }

    [Fact]
    public void ボイス_鳴らすと音が出て_離すとリリース後に止まる()
    {
        var p = new SynthPatch { AmpAttack = 0.001, AmpRelease = 0.001 };
        var v = new Voice(1);
        v.Start(60, 1f, 1, null, true, p, Rate);
        Assert.True(v.IsHeld);
        Assert.Equal(60, v.Note);
        Assert.Equal(1, v.StartOrder);
        Assert.Equal(1f, v.Velocity);
        Assert.True(RenderPeak(v, p, 2000) > 0.05f);
        v.Release();
        Assert.False(v.IsHeld);
        RenderPeak(v, p, 200);
        Assert.False(v.IsActive);
        Assert.Equal(-1, v.Note);
    }

    [Fact]
    public void ボイス_ポルタメント_下から上へ移る()
    {
        var p = new SynthPatch { Portamento = 0.01 };
        var v = new Voice(0);
        v.Start(60, 1f, 1, 48, true, p, Rate);
        Assert.Equal(48, v.CurrentPitch);
        RenderPeak(v, p, 240);
        Assert.True(v.CurrentPitch > 48 && v.CurrentPitch < 60);
        RenderPeak(v, p, 480);
        Assert.Equal(60, v.CurrentPitch);
    }

    [Fact]
    public void ボイス_ポルタメント_上から下へ移る()
    {
        var p = new SynthPatch { Portamento = 0.01 };
        var v = new Voice(0);
        v.Start(48, 1f, 1, 60, true, p, Rate);
        RenderPeak(v, p, 240);
        Assert.True(v.CurrentPitch < 60 && v.CurrentPitch > 48);
        RenderPeak(v, p, 480);
        Assert.Equal(48, v.CurrentPitch);
    }

    [Fact]
    public void ボイス_ポルタメント0なら開始音程を指定しても移らない()
    {
        var p = new SynthPatch { Portamento = 0 };
        var v = new Voice(0);
        v.Start(60, 1f, 1, 48, true, p, Rate);
        Assert.Equal(60, v.CurrentPitch);
    }

    [Fact]
    public void ボイス_鳴っている間にエンベロープを続けて音程だけ変える_レガート()
    {
        var p = new SynthPatch { AmpAttack = 0.001, AmpDecay = 0.001, AmpSustain = 0.5 };
        var v = new Voice(0);
        v.Start(60, 1f, 1, null, true, p, Rate);
        RenderPeak(v, p, 500);
        Assert.Equal(EnvelopeStage.Sustain, v.AmpEnvelope.Stage);
        v.Start(62, 1f, 2, 60, false, p, Rate);
        Assert.Equal(EnvelopeStage.Sustain, v.AmpEnvelope.Stage);
        v.Start(64, 1f, 3, 62, true, p, Rate);
        Assert.Equal(EnvelopeStage.Attack, v.AmpEnvelope.Stage);
    }

    [Fact]
    public void ボイス_止まっているときはレガート指定でもエンベロープを始める_Kill()
    {
        var p = new SynthPatch();
        var v = new Voice(0);
        v.Start(60, 1f, 1, null, false, p, Rate);
        Assert.Equal(EnvelopeStage.Attack, v.AmpEnvelope.Stage);
        v.IsSustained = true;
        v.Kill();
        Assert.False(v.IsActive);
        Assert.False(v.IsSustained);
        Assert.Equal(-1, v.Note);
    }

    [Fact]
    public void ボイス_LFOとフィルターエンベロープの変化を受ける()
    {
        var p = new SynthPatch { FilterEnvAmount = 1, FilterCutoff = 200 };
        var v = new Voice(0);
        v.Start(60, 1f, 1, null, true, p, Rate);
        float withMod = RenderPeak(v, p, 1000, new Modulation(1, 2, 0.5f));
        Assert.True(withMod > 0);
    }

    // ---- Arpeggiator ----

    private sealed class Recorder : IArpTarget
    {
        public List<int> On { get; } = new();
        public List<int> Off { get; } = new();

        public void ArpNoteOn(int note) => On.Add(note);

        public void ArpNoteOff(int note) => Off.Add(note);
    }

    private static List<int> Sequence(ArpMode mode, int octaves, int steps, params int[] notes)
    {
        var arp = new Arpeggiator();
        var p = new SynthPatch { ArpMode = mode, ArpOctaves = octaves };
        foreach (int n in notes)
        {
            arp.NoteOn(n);
        }

        var result = new List<int>();
        for (int i = 0; i < steps; i++)
        {
            result.Add(arp.NextNote(p));
        }

        return result;
    }

    [Fact]
    public void アルペジオ_上昇_オクターブ2()
    {
        Assert.Equal(new[] { 60, 64, 72, 76, 60 }, Sequence(ArpMode.Up, 2, 5, 64, 60));
    }

    [Fact]
    public void アルペジオ_下降()
    {
        Assert.Equal(new[] { 67, 64, 60, 67 }, Sequence(ArpMode.Down, 1, 4, 60, 64, 67));
    }

    [Fact]
    public void アルペジオ_往復()
    {
        Assert.Equal(new[] { 60, 64, 67, 64, 60, 64 }, Sequence(ArpMode.UpDown, 1, 6, 60, 64, 67));
    }

    [Fact]
    public void アルペジオ_往復_1音だけ()
    {
        Assert.Equal(new[] { 60, 60, 60 }, Sequence(ArpMode.UpDown, 1, 3, 60));
    }

    [Fact]
    public void アルペジオ_ランダム_押さえた音の中から選ぶ()
    {
        List<int> seq = Sequence(ArpMode.Random, 1, 50, 60, 64, 67);
        Assert.All(seq, n => Assert.Contains(n, new[] { 60, 64, 67 }));
        Assert.True(seq.Distinct().Count() > 1);
    }

    [Fact]
    public void アルペジオ_127を超える音は127にする()
    {
        Assert.Equal(new[] { 120, 127 }, Sequence(ArpMode.Up, 2, 2, 120));
    }

    [Fact]
    public void アルペジオ_同じ鍵盤は1つだけ_離すと消える()
    {
        var arp = new Arpeggiator();
        arp.NoteOn(60);
        arp.NoteOn(60);
        arp.NoteOn(55);
        Assert.Equal(new[] { 55, 60 }, arp.HeldNotes);
        arp.NoteOff(55);
        Assert.Equal(new[] { 60 }, arp.HeldNotes);
    }

    [Fact]
    public void アルペジオ_鍵盤が減って範囲外になっても続ける_下降と往復()
    {
        var p = new SynthPatch { ArpMode = ArpMode.Down };
        var arp = new Arpeggiator();
        arp.NoteOn(60);
        arp.NoteOn(64);
        arp.NoteOn(67);
        Assert.Equal(67, arp.NextNote(p));  // index 2
        arp.NoteOff(67);
        Assert.Equal(64, arp.NextNote(p));  // index 2 >= count 2 → 末尾

        var p2 = new SynthPatch { ArpMode = ArpMode.UpDown };
        var arp2 = new Arpeggiator();
        arp2.NoteOn(60);
        arp2.NoteOn(64);
        arp2.NoteOn(67);
        arp2.NextNote(p2);
        arp2.NextNote(p2);
        Assert.Equal(67, arp2.NextNote(p2)); // index 2
        arp2.NoteOff(67);
        Assert.Equal(60, arp2.NextNote(p2)); // 範囲外 → 末尾(1) から下降して 0
    }

    [Fact]
    public void アルペジオ_テンポに合わせて鳴らし_ゲートで止める()
    {
        // 120BPM・4分音符 → 1音 24000 サンプル、ゲート 50% → 12000 サンプルで止める
        var p = new SynthPatch { ArpTempo = 120, ArpStepsPerBeat = 1, ArpGate = 0.5 };
        var arp = new Arpeggiator();
        var rec = new Recorder();
        arp.NoteOn(60);
        arp.NoteOn(64);
        arp.Process(p, Rate, rec);
        Assert.Equal(new[] { 60 }, rec.On);
        Assert.Equal(60, arp.SoundingNote);
        for (int i = 0; i < 12000; i++)
        {
            arp.Process(p, Rate, rec);
        }

        Assert.Equal(new[] { 60 }, rec.Off);
        Assert.Equal(-1, arp.SoundingNote);
        for (int i = 0; i < 11998; i++)
        {
            arp.Process(p, Rate, rec);
        }

        Assert.Equal(new[] { 60 }, rec.On);
        for (int i = 0; i < 1; i++)
        {
            arp.Process(p, Rate, rec);
        }

        Assert.Equal(new[] { 60, 64 }, rec.On);
    }

    [Fact]
    public void アルペジオ_ゲート100パーセントなら次の音の直前に止める()
    {
        var p = new SynthPatch { ArpTempo = 300, ArpStepsPerBeat = 4, ArpGate = 1 };
        var arp = new Arpeggiator();
        var rec = new Recorder();
        arp.NoteOn(60);
        arp.NoteOn(62);
        for (int i = 0; i < 2401; i++)
        {
            arp.Process(p, Rate, rec);
        }

        Assert.Equal(new[] { 60, 62 }, rec.On);
        Assert.Equal(new[] { 60 }, rec.Off);
    }

    [Fact]
    public void アルペジオ_鍵盤を全部離すと止めて最初から()
    {
        var p = new SynthPatch { ArpGate = 1 };
        var arp = new Arpeggiator();
        var rec = new Recorder();
        arp.NoteOn(60);
        arp.NoteOn(64);
        arp.Process(p, Rate, rec);
        arp.NoteOff(60);
        arp.NoteOff(64);
        arp.Process(p, Rate, rec);
        Assert.Equal(new[] { 60 }, rec.Off);
        arp.Process(p, Rate, rec);       // 鳴っていないときも止める処理は安全
        arp.NoteOn(67);
        arp.Process(p, Rate, rec);
        Assert.Equal(67, rec.On[^1]);
    }

    [Fact]
    public void アルペジオ_Clearで止める()
    {
        var arp = new Arpeggiator();
        var rec = new Recorder();
        arp.NoteOn(60);
        arp.Process(new SynthPatch(), Rate, rec);
        arp.Clear(rec);
        Assert.Empty(arp.HeldNotes);
        Assert.Equal(new[] { 60 }, rec.Off);
    }
}
