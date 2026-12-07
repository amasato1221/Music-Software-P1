using MusicSoftware.Synth.Engine;

namespace MusicSoftware.Synth.Tests.Engine;

/// <summary>SynthEngine（音源）のテスト。</summary>
public class SynthEngineTests
{
    private static float[] Render(SynthEngine e, int frames = 2400)
    {
        var buffer = new float[frames * 2];
        e.Read(buffer);
        return buffer;
    }

    private static float Peak(float[] b) => b.Max(Math.Abs);

    private static SynthPatch Fast() => new()
    {
        AmpAttack = 0.001, AmpDecay = 0.001, AmpSustain = 1, AmpRelease = 0.001,
    };

    private sealed class FakePresets : IPresetSource
    {
        public IReadOnlyList<string> Names { get; } = new[] { "A", "B" };

        public SynthPatch? Find(string name) => name == "A" ? new SynthPatch { FilterCutoff = 123 } : null;
    }

    [Fact]
    public void 形式は48kHzステレオ()
    {
        var e = new SynthEngine();
        Assert.Equal(48000, e.WaveFormat.SampleRate);
        Assert.Equal(2, e.WaveFormat.Channels);
    }

    [Fact]
    public void 何も押さなければ無音()
    {
        var e = new SynthEngine();
        Assert.Equal(0f, Peak(Render(e)));
    }

    [Fact]
    public void NoteOnで音が出て_NoteOffで止まる()
    {
        var e = new SynthEngine();
        e.SetPatch(Fast());
        e.NoteOn(60, 1f);
        Assert.True(Peak(Render(e)) > 0.01f);
        Assert.Equal(1, e.ActiveVoiceCount);
        Assert.Equal(new[] { 60 }, e.ActiveNotes);
        e.NoteOff(60);
        Render(e);
        Assert.Equal(0, e.ActiveVoiceCount);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(128)]
    public void 範囲外のノートは無視する(int note)
    {
        var e = new SynthEngine();
        e.NoteOn(note, 1f);
        e.NoteOff(note);
        Render(e);
        Assert.Equal(0, e.ActiveVoiceCount);
    }

    [Fact]
    public void 同じノートは同じボイスを使う()
    {
        var e = new SynthEngine();
        e.NoteOn(60, 1f);
        e.NoteOn(60, 0.5f);
        Render(e, 10);
        Assert.Equal(1, e.ActiveVoiceCount);
    }

    [Fact]
    public void 同時発音は16音_17音目は最も古い音を奪う()
    {
        var e = new SynthEngine();
        for (int n = 40; n < 57; n++)
        {
            e.NoteOn(n, 1f);
        }

        Render(e, 10);
        Assert.Equal(SynthEngine.MaxVoices, e.ActiveVoiceCount);
        Assert.DoesNotContain(40, e.ActiveNotes);
        Assert.Contains(56, e.ActiveNotes);
    }

    [Fact]
    public void サステインペダル中のNoteOffは保留し_離すとリリース()
    {
        var e = new SynthEngine();
        e.SetPatch(Fast());
        e.SetControl(64, 1f);
        e.NoteOn(60, 1f);
        e.NoteOn(62, 1f);
        Render(e, 100);
        e.NoteOff(60);
        Render(e, 2400);
        Assert.Equal(2, e.ActiveVoiceCount);
        Assert.Contains(e.Voices, v => v.IsSustained);
        e.SetControl(64, 0f);
        e.NoteOff(62);
        Render(e, 2400);
        Assert.Equal(0, e.ActiveVoiceCount);
    }

    // 条件 v.IsActive && v.Note == note && v.IsHeld の（真・真・偽）：ペダルで伸ばしている音を再び離す
    [Fact]
    public void サステイン中に同じ鍵盤を2回離しても伸ばしたまま()
    {
        var e = new SynthEngine();
        e.SetPatch(Fast());
        e.SetControl(64, 1f);
        e.NoteOn(60, 1f);
        e.NoteOff(60);
        e.NoteOff(60);
        Render(e, 2400);
        Assert.Equal(1, e.ActiveVoiceCount);
        Assert.True(e.Voices[0].IsSustained);
    }

    [Fact]
    public void AllNotesOffですぐ止まる()
    {
        var e = new SynthEngine();
        e.NoteOn(60, 1f);
        e.NoteOn(64, 1f);
        Render(e, 10);
        e.AllNotesOff();
        Assert.Equal(0f, Peak(Render(e, 10)));
        Assert.Equal(0, e.ActiveVoiceCount);
    }

    [Fact]
    public void ピッチベンドとコントロール()
    {
        var e = new SynthEngine();
        e.SetPatch(Fast());
        e.NoteOn(69, 1f);
        e.SetPitchBend(2);
        e.SetControl(1, 1f);      // モジュレーション
        e.SetControl(7, 0.5f);    // 音量
        e.SetControl(10, 0f);     // パン：左いっぱい
        e.SetControl(99, 1f);     // 使わない番号は無視
        float[] b = Render(e);
        float left = Enumerable.Range(0, 2400).Max(i => Math.Abs(b[i * 2]));
        float right = Enumerable.Range(0, 2400).Max(i => Math.Abs(b[i * 2 + 1]));
        Assert.True(left > 0.01f);
        Assert.Equal(0f, right);
    }

    [Fact]
    public void 音量0なら無音()
    {
        var e = new SynthEngine();
        e.SetControl(7, 0f);
        e.NoteOn(60, 1f);
        Assert.Equal(0f, Peak(Render(e)));
    }

    [Theory]
    [InlineData(LfoTarget.Pitch)]
    [InlineData(LfoTarget.Filter)]
    [InlineData(LfoTarget.Volume)]
    public void LFOの適用先ごとに音が出る(LfoTarget target)
    {
        var e = new SynthEngine();
        SynthPatch p = Fast();
        p.LfoTarget = target;
        p.LfoDepth = 1;
        p.LfoRate = 20;
        e.SetPatch(p);
        e.NoteOn(60, 1f);
        Assert.True(Peak(Render(e)) > 0.001f);
        Assert.Equal(target, e.CurrentPatch.LfoTarget);
    }

    [Fact]
    public void 奇数個のバッファは最後を0で埋める()
    {
        var e = new SynthEngine();
        e.NoteOn(60, 1f);
        var buffer = new float[101];
        buffer[100] = 5f;
        Assert.Equal(101, e.Read(buffer));
        Assert.Equal(0f, buffer[100]);
    }

    [Fact]
    public void 大きな音はやわらかく抑える()
    {
        Assert.Equal(1f, SynthEngine.SoftClip(3f));
        Assert.Equal(-1f, SynthEngine.SoftClip(-3f));
        Assert.Equal(0f, SynthEngine.SoftClip(0f));
        Assert.Equal(1f, SynthEngine.SoftClip(1f), 5);
        Assert.Equal(0.6875f, SynthEngine.SoftClip(0.5f), 5);
    }

    [Fact]
    public void 音色の指定_nullは例外_名前を指定するとプリセット名が変わる()
    {
        var e = new SynthEngine();
        Assert.Throws<ArgumentNullException>(() => e.SetPatch(null!));
        e.SetPatch(new SynthPatch(), "テスト");
        Assert.Equal("テスト", e.PresetName);
        e.SetPatch(new SynthPatch());
        Assert.Equal("テスト", e.PresetName);
    }

    [Fact]
    public void プリセット_取り出し元なし()
    {
        var e = new SynthEngine();
        Assert.Empty(e.PresetNames);
        e.LoadPreset("A");
        Assert.Equal(string.Empty, e.PresetName);
    }

    [Fact]
    public void プリセット_あるものは読み込み_ないもの_nullは無視()
    {
        var e = new SynthEngine(new FakePresets());
        Assert.Equal(new[] { "A", "B" }, e.PresetNames);
        e.LoadPreset("B");
        e.LoadPreset(null!);
        Assert.Equal(string.Empty, e.PresetName);
        e.LoadPreset("A");
        Render(e, 1);
        Assert.Equal("A", e.PresetName);
        Assert.Equal(123, e.CurrentPatch.FilterCutoff);
    }

    [Fact]
    public void オシロスコープ_直近の出力を古い順に写す()
    {
        var e = new SynthEngine();
        e.SetPatch(Fast());
        e.NoteOn(60, 1f);
        Render(e, 3000);
        var scope = new float[SynthEngine.ScopeLength];
        e.CopyScope(scope);
        Assert.True(scope.Max(Math.Abs) > 0.01f);
        var small = new float[10];
        e.CopyScope(small);
        Assert.Equal(scope[^1], small[^1]);
        e.CopyScope(new float[SynthEngine.ScopeLength + 10]);   // 長すぎても安全
        Assert.Throws<ArgumentNullException>(() => e.CopyScope(null!));
    }

    [Fact]
    public void 破棄後は無音で_NoteOnも無視する()
    {
        var e = new SynthEngine();
        e.NoteOn(60, 1f);
        Render(e, 10);
        e.Dispose();
        e.NoteOn(62, 1f);
        Assert.Equal(0f, Peak(Render(e, 10)));
        Assert.Equal(0, e.ActiveVoiceCount);
    }

    // ---- モノ・レガート ----

    [Fact]
    public void モノ_1音だけ鳴らし_離すと前の鍵盤に戻る_エンベロープは最初から()
    {
        var e = new SynthEngine();
        SynthPatch p = Fast();
        p.VoiceMode = VoiceMode.Mono;
        p.AmpSustain = 0.5;
        e.SetPatch(p);
        e.NoteOn(60, 1f);
        e.NoteOn(64, 1f);
        Render(e, 500);
        Assert.Equal(1, e.ActiveVoiceCount);
        Assert.Equal(64, e.Voices[0].Note);
        e.NoteOff(60);            // 鳴っていない鍵盤を離しても変わらない
        Render(e, 10);
        Assert.Equal(64, e.Voices[0].Note);
        e.NoteOn(67, 1f);
        Render(e, 500);
        Assert.Equal(EnvelopeStage.Sustain, e.Voices[0].AmpEnvelope.Stage);
        e.NoteOff(67);            // 64 に戻る（モノはエンベロープを最初から）
        Render(e, 1);
        Assert.Equal(64, e.Voices[0].Note);
        Assert.Equal(EnvelopeStage.Attack, e.Voices[0].AmpEnvelope.Stage);
        e.NoteOff(64);
        Render(e, 2400);
        Assert.Equal(0, e.ActiveVoiceCount);
        e.NoteOff(70);            // 何も押していないときに離しても安全
        Render(e, 1);
    }

    [Fact]
    public void レガート_押したまま次を弾くとエンベロープを続ける()
    {
        var e = new SynthEngine();
        SynthPatch p = Fast();
        p.VoiceMode = VoiceMode.Legato;
        p.AmpSustain = 0.5;
        p.Portamento = 0.05;
        e.SetPatch(p);
        e.NoteOn(60, 1f);
        Render(e, 500);
        Assert.Equal(EnvelopeStage.Sustain, e.Voices[0].AmpEnvelope.Stage);
        e.NoteOn(64, 1f);
        Render(e, 1);
        Assert.Equal(EnvelopeStage.Sustain, e.Voices[0].AmpEnvelope.Stage);
        Assert.True(e.Voices[0].CurrentPitch < 64);       // ポルタメント中
        e.NoteOff(64);
        Render(e, 1);
        Assert.Equal(60, e.Voices[0].Note);
        Assert.Equal(EnvelopeStage.Sustain, e.Voices[0].AmpEnvelope.Stage);
    }

    [Fact]
    public void レガート_離した後に弾くとエンベロープを最初から()
    {
        var e = new SynthEngine();
        SynthPatch p = Fast();
        p.VoiceMode = VoiceMode.Legato;
        p.AmpRelease = 1;
        e.SetPatch(p);
        e.NoteOn(60, 1f);
        Render(e, 500);
        e.NoteOff(60);
        Render(e, 10);
        Assert.True(e.Voices[0].IsActive);                 // リリース中
        e.NoteOn(62, 1f);
        Render(e, 0);             // 命令の処理だけ行う
        Assert.Equal(EnvelopeStage.Attack, e.Voices[0].AmpEnvelope.Stage);
    }

    [Fact]
    public void モノ_サステインペダル中に離すと伸ばす()
    {
        var e = new SynthEngine();
        SynthPatch p = Fast();
        p.VoiceMode = VoiceMode.Mono;
        e.SetPatch(p);
        e.SetControl(64, 1f);
        e.NoteOn(60, 1f);
        Render(e, 100);
        e.NoteOff(60);
        Render(e, 2400);
        Assert.Equal(1, e.ActiveVoiceCount);
    }

    // ---- アルペジエーター ----

    [Fact]
    public void アルペジエーター_押さえた和音を1音ずつ鳴らす()
    {
        var e = new SynthEngine();
        SynthPatch p = Fast();
        p.ArpEnabled = true;
        p.ArpTempo = 300;
        p.ArpStepsPerBeat = 4;
        e.SetPatch(p);
        e.NoteOn(60, 1f);
        e.NoteOn(64, 1f);
        Render(e, 100);
        Assert.Equal(new[] { 60, 64 }, e.Arpeggiator.HeldNotes);
        Assert.Equal(new[] { 60 }, e.ActiveNotes);
        Render(e, 2400);
        Assert.Contains(64, e.ActiveNotes);
        e.NoteOff(60);
        e.NoteOff(64);
        Render(e, 4800);
        Assert.Empty(e.Arpeggiator.HeldNotes);
        Assert.Equal(0, e.ActiveVoiceCount);
    }

    [Fact]
    public void 発音方式を変えると鳴っている音を離す()
    {
        var e = new SynthEngine();
        SynthPatch p = Fast();
        e.SetPatch(p);
        e.NoteOn(60, 1f);
        Render(e, 100);
        SynthPatch arp = p.Clone();
        arp.ArpEnabled = true;
        e.SetPatch(arp);
        Render(e, 2400);
        Assert.DoesNotContain(e.Voices, v => v.IsHeld && v.Note == 60);

        SynthPatch mono = p.Clone();
        mono.VoiceMode = VoiceMode.Mono;
        e.SetPatch(mono);
        Render(e, 2400);
        Assert.Equal(0, e.ActiveVoiceCount);

        // 同じ方式のままの変更では離さない
        e.NoteOn(62, 1f);
        Render(e, 100);
        SynthPatch mono2 = mono.Clone();
        mono2.FilterCutoff = 500;
        e.SetPatch(mono2);
        Render(e, 100);
        Assert.Equal(1, e.ActiveVoiceCount);
    }
}
