using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Mixing;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>ShortTermLoudness（マスターの直近 3 秒のラウドネス、Issue #189）のテスト。docs/tests/シーケンサー_テスト仕様書.md 3.24。</summary>
public class ShortTermLoudnessTests
{
    private const int Rate = 48000;

    /// <summary>左右同じ 1kHz の正弦波（秒数分、ステレオ交互）。</summary>
    private static float[] Sine(double amplitude, double seconds)
    {
        int frames = (int)(Rate * seconds);
        var s = new float[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            float v = (float)(amplitude * Math.Sin(2 * Math.PI * 1000 * f / Rate));
            s[f * 2] = v;
            s[f * 2 + 1] = v;
        }

        return s;
    }

    [Fact]
    public void 作成_周波数が8000未満は例外()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new ShortTermLoudness(7999));

    [Fact]
    public void はじめと400ms未満は負の無限大()
    {
        var m = new ShortTermLoudness(Rate);
        Assert.Equal(double.NegativeInfinity, m.Lufs);
        m.Add(Sine(0.5, 0.39));
        Assert.Equal(double.NegativeInfinity, m.Lufs);
    }

    [Fact]
    public void 一定の音は書き出しの計測と同じ値になる()
    {
        float[] s = Sine(0.5, 3.0);
        var live = new ShortTermLoudness(Rate);
        live.Add(s);
        var export = new LoudnessMeter(Rate);
        export.Add(s);
        Assert.Equal(export.GetResult().IntegratedLufs, live.Lufs, 1);
        Assert.InRange(live.Lufs, -7.5, -5.5);   // 0.5（-6 dBFS）の正弦波・左右 → 約 -6 LUFS
    }

    [Fact]
    public void 三秒より古い音は外れる()
    {
        var m = new ShortTermLoudness(Rate);
        m.Add(Sine(1.0, 3.0));
        double loud = m.Lufs;
        m.Add(Sine(0.1, 3.0));   // 輪が一周して大きい音が外れる
        Assert.InRange(loud - m.Lufs, 19.5, 20.5);   // 振幅 1/10 → 20 dB 下がる
    }

    [Fact]
    public void 無音は負の無限大_端の1サンプルは捨てる()
    {
        var m = new ShortTermLoudness(Rate);
        m.Add(new float[(Rate * 2) + 1]);   // 奇数個（最後の 1 つは捨てる）
        Assert.Equal(double.NegativeInfinity, m.Lufs);
    }

    [Fact]
    public void Resetで負の無限大に戻り_ためた分も消える()
    {
        var m = new ShortTermLoudness(Rate);
        m.Add(Sine(0.5, 1.0));
        Assert.True(double.IsFinite(m.Lufs));
        m.Reset();
        Assert.Equal(double.NegativeInfinity, m.Lufs);
        m.Add(Sine(0.5, 0.3));
        Assert.Equal(double.NegativeInfinity, m.Lufs);
    }

    [Theory]
    [InlineData(-14.24, "-14.2 LUFS")]
    [InlineData(0.0, "0.0 LUFS")]
    [InlineData(double.NegativeInfinity, "-- LUFS")]
    [InlineData(double.NaN, "-- LUFS")]
    public void 表示(double lufs, string expected) => Assert.Equal(expected, ShortTermLoudness.Format(lufs));

    [Fact]
    public void ミキサーはマスターのラウドネスと処理した秒数を返す()
    {
        var p = new MusicSoftware.Sequencer.Model.SequencerProject();
        p.Tracks.Clear();
        p.Tracks.Add(new MusicSoftware.Sequencer.Model.SequencerTrack { Volume = 1f, Pan = 0.5f });
        var engine = new MixerEngine(Rate);
        engine.Apply(MixerSnapshot.Build(p, p.Tracks.Select(_ => true).ToArray()));
        float[] sine = Sine(0.5, 1.0);
        var temp = new float[sine.Length];
        var output = new float[sine.Length];
        engine.Render(output, (_, buffer) =>
        {
            sine.AsSpan(0, buffer.Length).CopyTo(buffer);
            return buffer.Length;
        }, temp);
        MixerMeters m = engine.TakeMeters();
        Assert.Equal(1.0, m.Seconds, 6);
        Assert.InRange(m.MasterLufs, -7.5, -5.5);
        Assert.Equal(0, engine.TakeMeters().Seconds);   // 読んだら 0 に戻る
    }
}
