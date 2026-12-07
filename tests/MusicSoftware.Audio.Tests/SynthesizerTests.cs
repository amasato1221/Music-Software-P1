using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Synthesis;

namespace MusicSoftware.Audio.Tests;

public class SineSynthesizerTests
{
    private static float Peak(SineSynthesizer s, int frames = 4800)
    {
        var buffer = new float[frames * 2];
        s.Read(buffer);
        return buffer.Max(Math.Abs);
    }

    [Fact]
    public void 基本情報()
    {
        using var s = new SineSynthesizer();
        Assert.Equal(48000, s.WaveFormat.SampleRate);
        Assert.Equal(2, s.WaveFormat.Channels);
        Assert.Equal(SineSynthesizer.DefaultPreset, s.PresetName);
        Assert.Equal(new[] { "サイン波" }, s.PresetNames);
        s.LoadPreset("なんでも");
        Assert.Equal("サイン波", s.PresetName);
    }

    [Fact]
    public void 鳴らしていない_無音()
    {
        using var s = new SineSynthesizer();
        Assert.Equal(0f, Peak(s));
    }

    [Fact]
    public void ノートオン_音が出る_ノートオフ後しばらくで消える()
    {
        using var s = new SineSynthesizer();
        s.NoteOn(69, 1f);
        Assert.InRange(Peak(s), 0.15f, 0.21f);
        s.NoteOff(69);
        Peak(s, 48000 / 2); // 0.5秒（リリース 0.15秒より長い）
        Assert.Equal(0, s.ActiveVoiceCount);
        Assert.Equal(0f, Peak(s));
    }

    [Fact]
    public void 範囲外のノート_無視()
    {
        using var s = new SineSynthesizer();
        s.NoteOn(-1, 1);
        s.NoteOn(128, 1);
        Assert.Equal(0, s.ActiveVoiceCount);
    }

    [Fact]
    public void 同じノートを再度オン_ボイスを使い回す_ベロシティは丸める()
    {
        using var s = new SineSynthesizer();
        s.NoteOn(60, 2f);
        s.NoteOff(60);
        s.NoteOn(60, -1f);
        Assert.Equal(1, s.ActiveVoiceCount);
        Assert.Equal(0f, Peak(s));
    }

    [Fact]
    public void 同時発音数を超える_最も古い音を止める()
    {
        using var s = new SineSynthesizer();
        for (int n = 40; n < 40 + SineSynthesizer.MaxVoices + 1; n++)
        {
            s.NoteOn(n, 0.5f);
        }

        Assert.Equal(SineSynthesizer.MaxVoices, s.ActiveVoiceCount);
        Assert.DoesNotContain(40, s.ActiveNotes);
        Assert.Contains(56, s.ActiveNotes);
    }

    /// <summary>NoteOff の判定「同じノート &amp;&amp; リリース中でない」と、サステインの有無の組み合わせ。</summary>
    [Fact]
    public void サステイン中のノートオフ_ペダルを離すまで鳴り続ける()
    {
        using var s = new SineSynthesizer();
        s.SetControl(64, 1f);
        s.NoteOn(60, 1f);
        s.NoteOn(64, 1f);
        s.NoteOff(60);
        s.NoteOff(62); // 鳴っていないノート
        Peak(s, 48000);
        Assert.Equal(2, s.ActiveVoiceCount);
        s.SetControl(64, 0f);
        Peak(s, 48000);
        Assert.Equal(1, s.ActiveVoiceCount); // 64 はノートオフしていないので残る
        s.NoteOff(64);
        s.NoteOff(64); // リリース中に再度オフしても問題ない
        Peak(s, 48000);
        Assert.Equal(0, s.ActiveVoiceCount);
    }

    [Fact]
    public void 全音停止()
    {
        using var s = new SineSynthesizer();
        s.NoteOn(60, 1f);
        s.NoteOn(64, 1f);
        s.AllNotesOff();
        Assert.Equal(0, s.ActiveVoiceCount);
    }

    [Fact]
    public void 音量とパン()
    {
        using var s = new SineSynthesizer();
        s.NoteOn(69, 1f);
        s.SetControl(10, 0f); // 左いっぱい
        var buffer = new float[9600];
        s.Read(buffer);
        float left = Enumerable.Range(0, 4800).Max(i => Math.Abs(buffer[i * 2]));
        float right = Enumerable.Range(0, 4800).Max(i => Math.Abs(buffer[i * 2 + 1]));
        Assert.True(left > 0.1f);
        Assert.Equal(0f, right);

        s.SetControl(10, 0.5f);
        s.SetControl(7, 0f);
        Assert.Equal(0f, Peak(s));
        s.SetControl(99, 1f); // 対象外のコントロールは無視
        s.SetControl(7, 5f);  // 1 に丸める
        Assert.True(Peak(s) > 0.1f);
    }

    [Fact]
    public void ピッチベンド_周期が変わる()
    {
        using var s = new SineSynthesizer();
        s.NoteOn(69, 1f);
        s.SetPitchBend(12f);
        var buffer = new float[48000 * 2];
        s.Read(buffer);
        // 1秒間の正→負の切り替わり回数でおおよその周波数を求める（880Hz 付近）
        int crossings = 0;
        for (int i = 2; i < buffer.Length; i += 2)
        {
            if (buffer[i - 2] > 0 && buffer[i] <= 0) crossings++;
        }

        Assert.InRange(crossings, 860, 900);
    }

    [Fact]
    public void 奇数長のバッファ_最後は0で埋める()
    {
        using var s = new SineSynthesizer();
        s.NoteOn(69, 1f);
        var buffer = new float[5];
        buffer[4] = 9f;
        Assert.Equal(5, s.Read(buffer));
        Assert.Equal(0f, buffer[4]);
    }
}

public class SynthesizerFactoryTests
{
    private sealed class MarkerFactory : ISynthesizerFactory
    {
        public string? LastPreset { get; private set; }

        public ISynthesizer Create(string? presetName = null)
        {
            LastPreset = presetName;
            return new SineSynthesizer();
        }
    }

    [Fact]
    public void サイン波の作成元()
    {
        Assert.IsType<SineSynthesizer>(new SineSynthesizerFactory().Create());
    }

    [Fact]
    public void 中継_転送先なしは仮の音源_ありは転送()
    {
        var fallback = new MarkerFactory();
        var proxy = new SynthesizerFactoryProxy(fallback);
        proxy.Create("A");
        Assert.Equal("A", fallback.LastPreset);
        var target = new MarkerFactory();
        proxy.Target = target;
        proxy.Create("B");
        Assert.Equal("B", target.LastPreset);
        Assert.Equal("A", fallback.LastPreset);
    }

    [Fact]
    public void 中継_既定の仮の音源はサイン波()
    {
        Assert.IsType<SineSynthesizer>(new SynthesizerFactoryProxy().Create());
    }
}
