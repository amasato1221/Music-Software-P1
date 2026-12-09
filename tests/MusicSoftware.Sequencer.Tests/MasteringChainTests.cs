using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// MasteringChain（書き出しと試聴で共通のマスタリング処理）、試聴用の解析（AudioExporter.RenderForMastering / PlanMastering）、
/// SequencePlayer.Mastering（再生への差し込み）のテスト。
/// </summary>
public sealed class MasteringChainTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private static MasteringPlan Plan(double low = 2, double high = -3, double ratio = 2, double goal = -14) => new(low, high, -20, ratio, goal, -1);

    private AudioExporter Exporter(ISynthesizerFactory? factory = null) =>
        new(factory ?? new SineSynthFactory(), new FakeMp3Encoder()) { DitherSeed = 1, TempFolder = _dir.Path };

    /// <summary>2秒の A4 が1トラック。</summary>
    private static SequencerProject Song()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 1f;
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480 * 4, 69, 100));
        return p;
    }

    private static float[] ReadAll(string path)
    {
        using var reader = new WaveFileReader(path);
        var data = new float[reader.SampleCount * reader.WaveFormat.Channels];
        reader.ToSampleProvider().Read(data.AsSpan());
        return data;
    }

    private static float[] Tone(int frames, float level)
    {
        var data = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            float v = level * (float)Math.Sin(2 * Math.PI * 440 * i / 48000);
            data[i * 2] = v;
            data[(i * 2) + 1] = v;
        }

        return data;
    }

    private string[] Leftovers() => Directory.GetFiles(_dir.Path, "msseq_*");

    // ───── MasteringChain ─────

    [Fact]
    public void 作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new MasteringChain(48000, null!));
        Assert.Throws<ArgumentNullException>(() => MasteringChain.From(48000, null!));
    }

    [Fact]
    public void 設定から作る_値を引き継ぐ()
    {
        MasteringPlan plan = Plan();
        var chain = MasteringChain.From(48000, new MasteringSettings(plan, 3.5));
        Assert.Same(plan, chain.Plan);
        Assert.Equal(3.5, chain.MakeupGainDb);
        Assert.Equal(239, chain.Latency);
        Assert.Equal(0, chain.CompReductionDb);
        Assert.Equal(0, chain.LimiterReductionDb);
    }

    [Fact]
    public void 一度にかけても_前半と後半に分けても同じ音()
    {
        float[] a = Tone(4800, 0.5f);
        float[] b = (float[])a.Clone();
        var whole = new MasteringChain(48000, Plan(), 6);
        var split = new MasteringChain(48000, Plan(), 6);
        whole.Process(a);
        split.Shape(b);
        split.Finish(b);
        Assert.Equal(a, b);
        Assert.True(whole.CompReductionDb > 0);
    }

    [Fact]
    public void 音量合わせ_dBの倍率をかけ_上限を超えればリミッターで抑える()
    {
        // EQ・コンプなし（0dB・比率1）、+6dB → 振幅は約 2 倍。上限 -1dBFS（0.891）を超える分は抑える
        var flat = new MasteringPlan(0, 0, 0, 1, -14, -1);
        var chain = new MasteringChain(48000, flat) { MakeupGainDb = 6.0206 };
        float[] block = Tone(4800, 0.25f);
        float before = block.Max(Math.Abs);
        chain.Process(block);
        Assert.InRange(block.Max(Math.Abs), (before * 2) - 0.01f, (before * 2) + 0.01f);
        Assert.Equal(0, chain.LimiterReductionDb);

        float[] loud = Tone(4800, 0.8f);
        chain.Process(loud);
        Assert.True(loud.Max(Math.Abs) <= 0.8913f + 1e-4f);
        Assert.True(chain.LimiterReductionDb > 0);
    }

    [Fact]
    public void 残りを出す_先読みの分()
    {
        var chain = new MasteringChain(48000, Plan());
        Assert.Equal(chain.Latency * 2, chain.Flush().Length);
    }

    // ───── 試聴用の解析（書き出しと同じ値になる） ─────

    [Fact]
    public void 解析_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => Exporter().RenderForMastering(null!, null, default));
        using RenderedMix mix = Exporter().RenderForMastering(Song(), null, default);
        Assert.Throws<ArgumentNullException>(() => AudioExporter.PlanMastering(null!, new MasteringOptions(MasteringCharacter.Balanced, 1, -14), null, default));
        Assert.Throws<ArgumentNullException>(() => AudioExporter.PlanMastering(mix, null!, null, default));
        Assert.Throws<ArgumentNullException>(() => new RenderedMix(null!, mix.Analysis));
        Assert.Throws<ArgumentNullException>(() => new RenderedMix("a", null!));
    }

    [Theory]
    [InlineData(MasteringCharacter.Balanced, 1.0, -14.0)]
    [InlineData(MasteringCharacter.Punch, 0.5, -9.0)]
    public void 解析_書き出しと同じ調整内容と音量合わせになる_Disposeで作業用ファイルを消す(MasteringCharacter character, double amount, double target)
    {
        var options = new MasteringOptions(character, amount, target);
        var progress = new ListProgress();
        RenderedMix mix = Exporter().RenderForMastering(Song(), progress, default);
        Assert.True(File.Exists(mix.Path));
        Assert.Equal(1, progress.Values[^1], 6);
        var planProgress = new ListProgress();
        MasteringSettings settings = AudioExporter.PlanMastering(mix, options, planProgress, default);
        Assert.Equal(1, planProgress.Values[^1], 6);

        MixExportResult exported = Exporter().ExportMix(Song(), _dir.File("m.wav"), new ExportOptions(AudioFormat.Wav32Float, 192, false, ExportScope.Mix, options), null, default);
        Assert.Equal(exported.Before, mix.Analysis);
        Assert.Equal(exported.Plan, settings.Plan);
        Assert.Equal(exported.MakeupGainDb, settings.MakeupGainDb, 9);

        mix.Dispose();
        Assert.False(File.Exists(mix.Path));
        Assert.Empty(Leftovers());
    }

    [Fact]
    public void 試聴の音_頭から鳴らせば書き出しの音と同じ_先読みの分だけ遅れる()
    {
        // 素のミックスに試聴と同じ処理（ブロックごと）をかけたものと、マスタリング補助つきの書き出しを比べる
        var options = new MasteringOptions(MasteringCharacter.Warm, 0.8, -11);
        Exporter().ExportMix(Song(), _dir.File("plain.wav"), new ExportOptions(AudioFormat.Wav32Float, 192, false, ExportScope.Mix, null), null, default);
        Exporter().ExportMix(Song(), _dir.File("m.wav"), new ExportOptions(AudioFormat.Wav32Float, 192, false, ExportScope.Mix, options), null, default);
        MasteringSettings settings;
        using (RenderedMix mix = Exporter().RenderForMastering(Song(), null, default))
        {
            settings = AudioExporter.PlanMastering(mix, options, null, default);
        }

        float[] live = ReadAll(_dir.File("plain.wav"));
        float[] exported = ReadAll(_dir.File("m.wav"));
        var chain = MasteringChain.From(48000, settings);
        for (int start = 0; start < live.Length; start += 512 * 2)
        {
            chain.Process(live.AsSpan(start, Math.Min(512 * 2, live.Length - start)));
        }

        int shift = chain.Latency * 2;
        for (int i = 0; i + shift < live.Length; i++)
        {
            Assert.Equal(exported[i], live[i + shift], 5);
        }
    }

    [Fact]
    public void 解析_中止したら作業用ファイルを残さない()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Exporter().RenderForMastering(Song(), null, cts.Token));
        Assert.Empty(Leftovers());

        using RenderedMix mix = Exporter().RenderForMastering(Song(), null, default);
        Assert.ThrowsAny<OperationCanceledException>(() => AudioExporter.PlanMastering(mix, new MasteringOptions(MasteringCharacter.Clear, 1, -14), null, cts.Token));
    }

    // ───── 再生への差し込み ─────

    [Fact]
    public void 再生_マスタリングをかけるとマスターの後で音が変わる_nullなら素通し_メトロノームにはかけない()
    {
        static (SequencePlayer Player, FakeSynth Synth) Create()
        {
            SequencerProject p = SequencerProject.CreateDefault();
            p.Tracks[0].Volume = 1f;
            var synth = new FakeSynth();
            var player = new SequencePlayer(new TransportClock());
            player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
            return (player, synth);
        }

        // 素通し
        var (plain, plainSynth) = Create();
        Assert.Null(plain.Mastering);
        plainSynth.NoteOn(60, 1);
        var a = new float[4800];
        plain.Read(a);

        // EQ・コンプなし、-6dB の音量合わせ → 先読みの分だけ遅れて半分の大きさ
        var (mastered, synth) = Create();
        var chain = new MasteringChain(48000, new MasteringPlan(0, 0, 0, 1, -14, -1), -6.0206);
        mastered.Mastering = chain;
        Assert.Same(chain, mastered.Mastering);
        synth.NoteOn(60, 1);
        var b = new float[4800];
        mastered.Read(b);
        Assert.Equal(0, b[0]);
        Assert.Equal(a[200] / 2, b[200 + (chain.Latency * 2)], 3);

        // 外せば素通しに戻る
        mastered.Mastering = null;
        var c = new float[4800];
        mastered.Read(c);
        Assert.Equal(a[200], c[200], 5);

        // メトロノームの音は処理の後に足す（無音に近いほど下げる設定でも、クリックは消えない）
        var (click, _) = Create();
        click.Mastering = new MasteringChain(48000, new MasteringPlan(0, 0, 0, 1, -14, -1), -20);
        click.MetronomeEnabled = true;
        click.StopAtEnd = false;
        click.Start(0);
        var d = new float[2000];
        click.Read(d);
        Assert.Contains(d.Take(100), v => Math.Abs(v) > 0.01f);
    }
}
