using System.ComponentModel;
using System.Text.Json;
using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.Effects.Plugins;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Recorder.Processing;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>Vst3Effect / チェーン・保存内容・ファイル処理での VST3 の扱いのテスト（テスト仕様書 3.11）。</summary>
public class Vst3EffectTests
{
    private const string PluginPath = @"C:\VST3\TONE3000.vst3";

    private static (Vst3Effect Effect, FakeVst3Host Host) Loaded(int sampleRate = 48000, byte[]? state = null, Action<FakeVst3Instance>? configure = null)
    {
        var host = new FakeVst3Host { Configure = configure };
        var effect = new Vst3Effect(host, PluginPath, null, "TONE3000", state);
        Assert.True(effect.EnsureLoaded(sampleRate));
        return (effect, host);
    }

    // ───────────── 作成 ─────────────

    [Fact]
    public void 作成_引数の確認と表示名()
    {
        var host = new FakeVst3Host();
        Assert.Throws<ArgumentNullException>(() => new Vst3Effect(null!, PluginPath, null, "A", null));
        Assert.ThrowsAny<ArgumentException>(() => new Vst3Effect(host, " ", null, "A", null));
        Assert.ThrowsAny<ArgumentException>(() => new Vst3Effect(host, null!, null, "A", null));

        var named = new Vst3Effect(host, "dir/Amp.vst3", "ID", "名前", null);
        Assert.Equal("名前", named.Name);
        Assert.Equal(Vst3Effect.Id, named.TypeId);
        Assert.Equal("ID", named.ClassId);
        Assert.Equal("dir/Amp.vst3", named.PluginPath);
        Assert.Empty(named.Parameters);
        Assert.False(named.IsLoaded);
        Assert.Null(named.Instance);
        Assert.Null(named.LastError);

        // 表示名が空ならファイル名（拡張子なし）
        Assert.Equal("Amp", new Vst3Effect(host, "dir/Amp.vst3", null, " ", null).Name);
        Assert.Equal("Amp", new Vst3Effect(host, "dir/Amp.vst3", null, null, null).Name);
    }

    // ───────────── 読み込み ─────────────

    [Fact]
    public void 読み込み_周波数が0以下なら例外()
    {
        var effect = new Vst3Effect(new FakeVst3Host(), PluginPath, null, null, null);
        Assert.Throws<ArgumentOutOfRangeException>(() => effect.EnsureLoaded(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => effect.EnsureLoaded(-1));
    }

    [Fact]
    public void 読み込み_初回は読み込み_classIdが確定する()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded(44100);
        Assert.True(effect.IsLoaded);
        Assert.Same(host.Created[0], effect.Instance);
        Assert.Equal((PluginPath, (string?)null, 44100, Vst3Effect.MaxBlockFrames), host.Loads[0]);
        Assert.Equal("CLASS-1", effect.ClassId);
        Assert.Null(effect.LastError);
        Assert.Null(host.Created[0].LoadedState);   // 保存した設定がなければ戻さない
    }

    [Fact]
    public void 読み込み_同じ周波数で読み込み済みなら何もしない()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded();
        Assert.True(effect.EnsureLoaded(48000));
        Assert.Single(host.Loads);
    }

    [Fact]
    public void 読み込み_周波数が変わると設定を引き継いで読み込み直し_古いものを閉じる()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded(48000);
        host.Created[0].State = [9, 9];
        Assert.True(effect.EnsureLoaded(44100));
        Assert.Equal(2, host.Loads.Count);
        Assert.Equal("CLASS-1", host.Loads[1].ClassId);   // 2回目は確定した種類で読む
        Assert.True(host.Created[0].Disposed);
        Assert.False(host.Created[1].Disposed);
        Assert.Equal(new byte[] { 9, 9 }, host.Created[1].LoadedState);
        Assert.Same(host.Created[1], effect.Instance);
    }

    [Fact]
    public void 読み込み_処理エラーで止まったあとは同じ周波数でも読み込み直す()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded();
        host.Created[0].ProcessError = new InvalidOperationException("壊れた");
        effect.Prepare(48000, 2);
        effect.Process(new float[] { 1, 1 });
        Assert.Contains("壊れた", effect.LastError);

        Assert.True(effect.EnsureLoaded(48000));
        Assert.Equal(2, host.Loads.Count);
        Assert.Null(effect.LastError);
        float[] samples = [1, 1];
        effect.Process(samples);
        Assert.Equal(new[] { 0.5f, 0.5f }, samples);   // また効くようになる
    }

    [Fact]
    public void 読み込み_保存した設定を戻す()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded(state: [7, 8]);
        Assert.Equal(new byte[] { 7, 8 }, host.Created[0].LoadedState);
        Assert.Null(effect.LastError);
    }

    [Fact]
    public void 読み込み_設定を戻せなくても使えるようにし_理由を残す()
    {
        (Vst3Effect effect, _) = Loaded(state: [7], configure: i => i.LoadStateError = new InvalidDataException("形式違い"));
        Assert.True(effect.IsLoaded);
        Assert.Contains("保存した設定を戻せませんでした", effect.LastError);
        Assert.Contains("形式違い", effect.LastError);
    }

    [Fact]
    public void 読み込み_読み込めなければfalse_読み込み済みのものは残す()
    {
        var host = new FakeVst3Host { LoadError = new FileNotFoundException("ない") };
        var effect = new Vst3Effect(host, PluginPath, null, null, null);
        Assert.False(effect.EnsureLoaded(48000));
        Assert.False(effect.IsLoaded);
        Assert.Equal("読み込めませんでした: ない", effect.LastError);

        // 読み込み済みで周波数を変えようとして失敗した場合は、前のものを閉じない（素通しになる）
        host.LoadError = null;
        Assert.True(effect.EnsureLoaded(48000));
        host.LoadError = new InvalidOperationException("失敗");
        Assert.False(effect.EnsureLoaded(44100));
        Assert.False(host.Created[0].Disposed);
        Assert.Same(host.Created[0], effect.Instance);
        float[] samples = [1, 1];
        effect.Prepare(44100, 2);
        effect.Process(samples);
        Assert.Equal(new[] { 1f, 1f }, samples);
    }

    [Fact]
    public void 読み込み_閉じたあとはfalse()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded();
        effect.Dispose();
        Assert.False(effect.EnsureLoaded(48000));
        Assert.Contains("閉じています", effect.LastError);
        Assert.Single(host.Loads);
    }

    // ───────────── 設定の取り出し・閉じる ─────────────

    [Fact]
    public void 設定_未読み込みなら渡された設定_読み込み済みならプラグインの設定()
    {
        var host = new FakeVst3Host();
        var effect = new Vst3Effect(host, PluginPath, null, null, [5]);
        Assert.Equal(new byte[] { 5 }, effect.SaveState());
        Assert.Null(new Vst3Effect(host, PluginPath, null, null, null).SaveState());

        Assert.True(effect.EnsureLoaded(48000));
        host.Created[0].State = [6, 6];
        Assert.Equal(new byte[] { 6, 6 }, effect.SaveState());
    }

    [Fact]
    public void 設定_取り出せないときは前の設定を返し_理由を残す()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded(state: [4]);
        host.Created[0].SaveError = new InvalidOperationException("だめ");
        Assert.Equal(new byte[] { 4 }, effect.SaveState());
        Assert.Contains("だめ", effect.LastError);
    }

    [Fact]
    public void 閉じる_設定を残してプラグインを閉じ_2回目は何もしない()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded();
        host.Created[0].State = [3, 3];
        effect.Dispose();
        Assert.True(host.Created[0].Disposed);
        Assert.False(effect.IsLoaded);
        Assert.Equal(new byte[] { 3, 3 }, effect.SaveState());
        effect.Dispose();

        // 読み込む前に閉じても問題ない
        var never = new Vst3Effect(host, PluginPath, null, null, null);
        never.Dispose();
        Assert.False(never.IsLoaded);
    }

    [Fact]
    public void Resetは何もしない()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded();
        effect.Reset();
        Assert.False(host.Created[0].Disposed);
        Assert.True(effect.IsLoaded);
    }

    // ───────────── 余韻 ─────────────

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(2.5, 2.5)]
    [InlineData(-1.0, 0.0)]
    [InlineData(99.0, Vst3Effect.MaxTailSeconds)]
    [InlineData(double.PositiveInfinity, Vst3Effect.MaxTailSeconds)]
    [InlineData(double.NaN, 0.0)]
    public void 余韻_0から10秒に収める(double reported, double expected)
    {
        (Vst3Effect effect, _) = Loaded(configure: i => i.TailSeconds = reported);
        Assert.Equal(expected, effect.TailSeconds);
    }

    [Fact]
    public void 余韻_未読み込みなら0()
    {
        Assert.Equal(0, new Vst3Effect(new FakeVst3Host(), PluginPath, null, null, null).TailSeconds);
    }

    // ───────────── チャンネル数の変換（MCC: 写し先1ch && 写し元が複数） ─────────────

    [Fact]
    public void チャンネル変換_写し先1chで写し元2chなら平均()
    {
        float[] dst = new float[2];
        Vst3Effect.MapChannels([1f, 3f, -2f, 0f], 2, dst, 1, 2);
        Assert.Equal(new[] { 2f, -1f }, dst);
    }

    [Fact]
    public void チャンネル変換_写し先1chで写し元1chならそのまま()
    {
        float[] dst = new float[2];
        Vst3Effect.MapChannels([0.25f, -0.5f], 1, dst, 1, 2);
        Assert.Equal(new[] { 0.25f, -0.5f }, dst);
    }

    [Fact]
    public void チャンネル変換_写し先2chで写し元2chならそのまま()
    {
        float[] dst = new float[4];
        Vst3Effect.MapChannels([1f, 2f, 3f, 4f], 2, dst, 2, 2);
        Assert.Equal(new[] { 1f, 2f, 3f, 4f }, dst);
    }

    [Fact]
    public void チャンネル変換_写し先2chで写し元1chなら両方に同じ値()
    {
        float[] dst = new float[4];
        Vst3Effect.MapChannels([1f, 2f], 1, dst, 2, 2);
        Assert.Equal(new[] { 1f, 1f, 2f, 2f }, dst);
    }

    // ───────────── 処理 ─────────────

    [Fact]
    public void 処理_ステレオのチェーンにステレオのプラグイン()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded();
        effect.Prepare(48000, 2);
        float[] samples = [1f, -1f, 0.5f, 0.25f];
        effect.Process(samples);
        Assert.Equal(new[] { 0.5f, -0.5f, 0.25f, 0.125f }, samples);
        Assert.Equal(new[] { 2 }, host.Created[0].ProcessedFrames);
    }

    [Fact]
    public void 処理_モノラルのチェーンに_モノラル入力ステレオ出力のプラグイン()
    {
        (Vst3Effect effect, _) = Loaded(configure: i => i.InputChannels = 1);
        effect.Prepare(48000, 1);
        float[] samples = [1f, 0.5f];
        effect.Process(samples);
        Assert.Equal(new[] { 0.5f, 0.25f }, samples);   // ステレオ出力を平均して1chへ
    }

    [Fact]
    public void 処理_ステレオのチェーンに_モノラルのプラグイン()
    {
        (Vst3Effect effect, _) = Loaded(configure: i => { i.InputChannels = 1; i.OutputChannels = 1; });
        effect.Prepare(48000, 2);
        float[] samples = [1f, 0f];
        effect.Process(samples);
        Assert.Equal(new[] { 0.25f, 0.25f }, samples);   // 平均 0.5 → ×0.5 → 両方へ
    }

    [Fact]
    public void 処理_最大フレーム数ごとに分けて渡す()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded(configure: i => i.MaxBlockFrames = 3);
        effect.Prepare(48000, 1);
        float[] samples = Enumerable.Repeat(1f, 7).ToArray();
        effect.Process(samples);
        Assert.Equal(new[] { 3, 3, 1 }, host.Created[0].ProcessedFrames);
        Assert.All(samples, v => Assert.Equal(0.5f, v));
    }

    [Fact]
    public void 処理_プラグインの最大がこちらより大きくてもこちらの最大で分ける()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded(configure: i => i.MaxBlockFrames = Vst3Effect.MaxBlockFrames * 2);
        effect.Prepare(48000, 1);
        effect.Process(new float[Vst3Effect.MaxBlockFrames + 1]);
        Assert.Equal(new[] { Vst3Effect.MaxBlockFrames, 1 }, host.Created[0].ProcessedFrames);
    }

    [Fact]
    public void 処理_OFFなら素通し()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded();
        effect.Enabled = false;
        effect.Prepare(48000, 2);
        float[] samples = [1f, 1f];
        effect.Process(samples);
        Assert.Equal(new[] { 1f, 1f }, samples);
        Assert.Empty(host.Created[0].ProcessedFrames);
    }

    // 素通しの条件（MCC）: 未読み込み || 止まっている || 周波数が違う。それぞれ単独で真、すべて偽（上の処理テスト）

    [Fact]
    public void 処理_未読み込みなら素通し()
    {
        var effect = new Vst3Effect(new FakeVst3Host(), PluginPath, null, null, null);
        effect.Prepare(48000, 2);
        float[] samples = [1f, 1f];
        effect.Process(samples);
        Assert.Equal(new[] { 1f, 1f }, samples);
    }

    [Fact]
    public void 処理_エラーが起きたら止めて以後は素通し()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded();
        host.Created[0].ProcessError = new InvalidOperationException("落ちた");
        effect.Prepare(48000, 2);
        float[] samples = [1f, 1f];
        effect.Process(samples);   // 例外は外へ出さない
        Assert.Equal("処理中にエラーが起きたため止めました: 落ちた", effect.LastError);

        host.Created[0].ProcessError = null;
        effect.Process(samples);
        Assert.Equal(new[] { 1f, 1f }, samples);
        Assert.Empty(host.Created[0].ProcessedFrames);
    }

    [Fact]
    public void 処理_周波数が違えば素通し()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded(48000);
        effect.Prepare(44100, 2);
        float[] samples = [1f, 1f];
        effect.Process(samples);
        Assert.Equal(new[] { 1f, 1f }, samples);
        Assert.Empty(host.Created[0].ProcessedFrames);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(3, 2)]
    [InlineData(2, 0)]
    [InlineData(2, 3)]
    public void 処理_対応していないチャンネル数なら止める(int input, int output)
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded(configure: i => { i.InputChannels = input; i.OutputChannels = output; });
        effect.Prepare(48000, 2);
        float[] samples = [1f, 1f];
        effect.Process(samples);
        Assert.Equal(new[] { 1f, 1f }, samples);
        Assert.Contains("対応していないチャンネル数", effect.LastError);
        Assert.Empty(host.Created[0].ProcessedFrames);
    }

    [Fact]
    public void 処理_プラグインの最大フレーム数が0なら止める()
    {
        (Vst3Effect effect, _) = Loaded(configure: i => i.MaxBlockFrames = 0);
        effect.Prepare(48000, 2);
        float[] samples = [1f, 1f];
        effect.Process(samples);
        Assert.Equal(new[] { 1f, 1f }, samples);
        Assert.Contains("0 です", effect.LastError);
    }

    // ───────────── チェーン ─────────────

    [Fact]
    public void チェーン_外したVST3は閉じ_残したものと普通のエフェクトはそのまま()
    {
        var host = new FakeVst3Host();
        var chain = new EffectChain();
        var a = new Vst3Effect(host, "a.vst3", null, null, null);
        var b = new Vst3Effect(host, "b.vst3", null, null, null);
        var reverb = new ReverbEffect();
        chain.ReplaceAll([a, b, reverb]);
        Assert.Empty(chain.LoadPlugins(48000));
        Assert.Equal(2, host.Created.Count);

        chain.Remove(reverb);   // IDisposable でないものを外す
        chain.ReplaceAll([b]);   // a を外し、b は残す
        Assert.True(host.Created[0].Disposed);
        Assert.False(host.Created[1].Disposed);

        chain.Remove(b);
        Assert.True(host.Created[1].Disposed);
    }

    [Fact]
    public void チェーン_読み込めないものの一覧を返す()
    {
        var host = new FakeVst3Host { LoadError = new IOException("壊れている") };
        var chain = new EffectChain();
        chain.Add(new ReverbEffect());
        chain.Add(new Vst3Effect(host, "x.vst3", null, "X", null));
        Assert.Equal(new[] { "X: 読み込めませんでした: 壊れている" }, chain.LoadPlugins(48000));
    }

    [Fact]
    public void チェーン_DisposeEffectsは並びを残して閉じる()
    {
        var host = new FakeVst3Host();
        var chain = new EffectChain();
        var plugin = new Vst3Effect(host, "x.vst3", null, null, null);
        chain.Add(new DelayEffect());
        chain.Add(plugin);
        chain.LoadPlugins(48000);
        chain.DisposeEffects();
        Assert.Equal(2, chain.Effects.Count);
        Assert.True(host.Created[0].Disposed);
    }

    [Fact]
    public void チェーン_モニター経路でVST3がかかる()
    {
        (Vst3Effect effect, _) = Loaded();
        var chain = new EffectChain();
        chain.Add(effect);
        var provider = chain.Attach(new ArraySampleProvider([1f, 1f, 1f, 1f], 48000, 2));
        float[] buffer = new float[4];
        Assert.Equal(4, provider.Read(buffer));
        Assert.All(buffer, v => Assert.Equal(0.5f, v));
    }

    // ───────────── 保存内容 ─────────────

    [Fact]
    public void 保存内容_VST3は場所と種類と名前と設定を保存し_往復できる()
    {
        (Vst3Effect effect, FakeVst3Host host) = Loaded();
        effect.Enabled = false;
        host.Created[0].State = [10, 20, 30];
        var chain = new EffectChain();
        chain.Add(effect);
        chain.Add(new ReverbEffect());

        List<EffectState> states = EffectChainSerializer.ToStates(chain);
        Assert.Equal(Vst3Effect.Id, states[0].Type);
        Assert.False(states[0].Enabled);
        Assert.Equal(PluginPath, states[0].PluginPath);
        Assert.Equal("CLASS-1", states[0].PluginClassId);
        Assert.Equal("TONE3000", states[0].PluginName);
        Assert.Equal(Convert.ToBase64String([10, 20, 30]), states[0].PluginState);
        Assert.Empty(states[0].Values);
        Assert.Null(states[1].PluginPath);

        // JSON にしても普通のエフェクトには Plugin の項目が出ない
        string json = JsonSerializer.Serialize(new EffectPreset { Name = "p", Effects = states });
        EffectPreset back = JsonSerializer.Deserialize<EffectPreset>(json)!;
        Assert.Equal(1, json.Split("PluginPath").Length - 1);

        var host2 = new FakeVst3Host();
        List<IEffect> created = EffectChainSerializer.CreateEffects(back.Effects, host2);
        var restored = Assert.IsType<Vst3Effect>(created[0]);
        Assert.False(restored.Enabled);
        Assert.Equal("TONE3000", restored.Name);
        Assert.Equal("CLASS-1", restored.ClassId);
        Assert.True(restored.EnsureLoaded(48000));
        Assert.Equal(new byte[] { 10, 20, 30 }, host2.Created[0].LoadedState);
        Assert.IsType<ReverbEffect>(created[1]);
    }

    [Fact]
    public void 保存内容_設定がないVST3はPluginStateなし()
    {
        var chain = new EffectChain();
        chain.Add(new Vst3Effect(new FakeVst3Host(), PluginPath, null, null, null));
        EffectState state = EffectChainSerializer.ToStates(chain)[0];
        Assert.Null(state.PluginState);
        Assert.Null(state.PluginClassId);
    }

    [Fact]
    public void 保存内容_場所がないVST3は飛ばし_設定が空や壊れていれば初期設定()
    {
        var host = new FakeVst3Host();
        List<IEffect> created = EffectChainSerializer.CreateEffects(
        [
            new EffectState { Type = Vst3Effect.Id, PluginPath = null },
            new EffectState { Type = Vst3Effect.Id, PluginPath = " " },
            new EffectState { Type = Vst3Effect.Id, PluginPath = "a.vst3", PluginState = "" },
            new EffectState { Type = Vst3Effect.Id, PluginPath = "b.vst3", PluginState = "!!壊れた!!" },
        ], host);
        Assert.Equal(2, created.Count);
        Assert.All(created, e => Assert.Null(((Vst3Effect)e).SaveState()));
    }

    [Fact]
    public void 保存内容_ホストを渡さなければ使えない環境として作り_読み込みは失敗する()
    {
        List<IEffect> created = EffectChainSerializer.CreateEffects([new EffectState { Type = Vst3Effect.Id, PluginPath = "a.vst3" }]);
        var effect = Assert.IsType<Vst3Effect>(Assert.Single(created));
        Assert.False(effect.EnsureLoaded(48000));
        Assert.Contains("使えません", effect.LastError);
    }

    [Fact]
    public void 使えないホスト_何も見つからず_読み込みと画面は例外()
    {
        UnsupportedVst3Host host = UnsupportedVst3Host.Instance;
        Assert.False(host.IsAvailable);
        Assert.Empty(host.Scan());
        Assert.Throws<NotSupportedException>(() => host.Load("a", null, 48000, 16));
        Assert.Throws<NotSupportedException>(() => host.ShowEditor(new FakeVst3Instance(), "t"));
        Assert.Same(host, RecorderPlatform.CreateDefault().Vst3Host);
    }

    // ───────────── ファイルへの適用 ─────────────

    [Fact]
    public void ファイル処理_VST3をファイルの周波数で読み込んでかけ_最後に閉じる()
    {
        using var temp = new TempDir();
        string source = temp.File("in.wav");
        string dest = temp.File("out.wav");
        TestAudio.WriteWav(source, Enumerable.Repeat(0.5f, 2000).ToArray(), 44100, 1);
        var host = new FakeVst3Host();
        var processor = new FileEffectProcessor(new WaveFileOpener(), PhysicalRecorderFileSystem.Instance, host);
        var states = new List<EffectState> { new() { Type = Vst3Effect.Id, PluginPath = PluginPath, PluginState = Convert.ToBase64String([1]) } };

        processor.Process(source, dest, states, 16, null, CancellationToken.None);

        Assert.Equal(44100, host.Loads[0].SampleRate);
        Assert.Equal(new byte[] { 1 }, host.Created[0].LoadedState);
        Assert.True(host.Created[0].Disposed);
        (float[] samples, _) = TestAudio.ReadWav(dest);
        Assert.Equal(2000, samples.Length);
        Assert.All(samples, v => Assert.InRange(v, 0.24f, 0.26f));
    }

    [Fact]
    public void ファイル処理_VST3を読み込めなければ例外でファイルを作らない()
    {
        using var temp = new TempDir();
        string source = temp.File("in.wav");
        string dest = temp.File("out.wav");
        TestAudio.WriteWav(source, new float[100], 48000, 1);
        var host = new FakeVst3Host { LoadError = new FileNotFoundException("見つからない") };
        var processor = new FileEffectProcessor(new WaveFileOpener(), PhysicalRecorderFileSystem.Instance, host);
        var states = new List<EffectState> { new() { Type = Vst3Effect.Id, PluginPath = PluginPath, PluginName = "Amp" } };

        var ex = Assert.Throws<InvalidOperationException>(() => processor.Process(source, dest, states, 16, null, CancellationToken.None));
        Assert.Contains("Amp: 読み込めませんでした: 見つからない", ex.Message);
        Assert.False(File.Exists(dest));
    }

    [Fact]
    public void ファイル処理_書き込み中に失敗してもVST3を閉じる()
    {
        using var temp = new TempDir();
        string source = temp.File("in.wav");
        TestAudio.WriteWav(source, new float[100], 48000, 1);
        var host = new FakeVst3Host();
        var files = new FakeFileSystem { CreateError = new IOException("書けない") };
        var processor = new FileEffectProcessor(new WaveFileOpener(), files, host);
        var states = new List<EffectState> { new() { Type = Vst3Effect.Id, PluginPath = PluginPath } };

        Assert.Throws<IOException>(() => processor.Process(source, temp.File("out.wav"), states, 16, null, CancellationToken.None));
        Assert.True(host.Created[0].Disposed);
    }

    [Fact]
    public void ファイル処理_ホストを渡さなければVST3は使えない()
    {
        using var temp = new TempDir();
        string source = temp.File("in.wav");
        TestAudio.WriteWav(source, new float[100], 48000, 1);
        var processor = new FileEffectProcessor(new WaveFileOpener(), PhysicalRecorderFileSystem.Instance);
        var states = new List<EffectState> { new() { Type = Vst3Effect.Id, PluginPath = PluginPath } };
        Assert.Throws<InvalidOperationException>(() => processor.Process(source, temp.File("out.wav"), states, 16, null, CancellationToken.None));
    }

    // ───────────── エフェクトの表示 ─────────────

    [Fact]
    public void 表示_VST3かどうかと問題の表示()
    {
        var normal = new EffectViewModel(new ReverbEffect());
        Assert.False(normal.IsPlugin);
        Assert.Equal("", normal.StatusText);
        Assert.False(normal.HasStatus);

        var host = new FakeVst3Host { LoadError = new IOException("壊れている") };
        var effect = new Vst3Effect(host, PluginPath, null, null, null);
        var plugin = new EffectViewModel(effect);
        Assert.True(plugin.IsPlugin);
        Assert.Equal("", plugin.StatusText);   // 問題がなければ空
        Assert.False(plugin.HasStatus);

        var changed = new List<string?>();
        ((INotifyPropertyChanged)plugin).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        effect.EnsureLoaded(48000);
        plugin.RefreshStatus();
        Assert.Equal(new[] { nameof(EffectViewModel.StatusText), nameof(EffectViewModel.HasStatus) }, changed);
        Assert.Equal("読み込めませんでした: 壊れている", plugin.StatusText);
        Assert.True(plugin.HasStatus);
    }
}
