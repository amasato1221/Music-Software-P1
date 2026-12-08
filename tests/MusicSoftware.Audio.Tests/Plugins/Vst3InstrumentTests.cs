using MusicSoftware.Audio.Plugins;

namespace MusicSoftware.Audio.Tests.Plugins;

/// <summary>VST3 の楽器（Vst3Instrument）・保存情報（Vst3PluginReference）・チャンネル変換のテスト（共通基盤テスト仕様書 1.x「VST3 共通部品」）。</summary>
public class Vst3InstrumentTests
{
    private const string PluginPath = @"C:\VST3\Synth.vst3";

    private static (Vst3Instrument Instrument, FakeVst3Host Host) Loaded(byte[]? state = null, Action<FakeVst3Instance>? configure = null)
    {
        var host = new FakeVst3Host { Configure = configure };
        var instrument = new Vst3Instrument(host, PluginPath, null, "Synth", state);
        Assert.True(instrument.EnsureLoaded());
        return (instrument, host);
    }

    private static float[] Read(Vst3Instrument instrument, int frames)
    {
        var buffer = new float[frames * 2];
        Assert.Equal(buffer.Length, instrument.Read(buffer));
        return buffer;
    }

    // ───────────── 作成 ─────────────

    [Fact]
    public void 作成_引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new Vst3Instrument(null!, PluginPath, null, "A", null));
        Assert.ThrowsAny<ArgumentException>(() => new Vst3Instrument(new FakeVst3Host(), " ", null, "A", null));
        Assert.Throws<ArgumentNullException>(() => new Vst3Instrument(new FakeVst3Host(), (Vst3PluginReference)null!));
    }

    [Theory]
    [InlineData(null, "Synth")]
    [InlineData(" ", "Synth")]
    [InlineData("名前", "名前")]
    public void 作成_表示名が空ならファイル名(string? name, string expected)
    {
        var instrument = new Vst3Instrument(new FakeVst3Host(), PluginPath, null, name, null);
        Assert.Equal(expected, instrument.Name);
        Assert.Equal("VST3: " + expected, instrument.PresetName);
        Assert.Empty(instrument.PresetNames);
        Assert.Equal(48000, instrument.WaveFormat.SampleRate);
        Assert.Equal(2, instrument.WaveFormat.Channels);
        Assert.False(instrument.IsLoaded);
        Assert.Null(instrument.Instance);
        Assert.Null(instrument.LastError);
        instrument.LoadPreset("何でも");
        Assert.Equal(PluginPath, instrument.PluginPath);
    }

    [Fact]
    public void 作成_保存情報から作ると設定と種類のIDを引き継ぐ()
    {
        var reference = new Vst3PluginReference { Path = PluginPath, ClassId = "C-9", Name = "S" };
        reference.SetStateBytes([7, 8]);
        var host = new FakeVst3Host();
        var instrument = new Vst3Instrument(host, reference);
        Assert.True(instrument.EnsureLoaded());
        Assert.Equal("C-9", host.Loads.Single().ClassId);
        Assert.Equal(new byte[] { 7, 8 }, host.Created.Single().LoadedState);
    }

    // ───────────── 読み込み（MCC: 閉じた / 読み込み済み && 止まっていない / 読み込み失敗 / 設定あり && 戻せない） ─────────────

    [Fact]
    public void 読み込み_楽器として48kHzで読み込む()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded();
        Assert.True(instrument.IsLoaded);
        Assert.Equal(Vst3PluginKind.Instrument, host.LoadKinds.Single());
        Assert.Equal((PluginPath, (string?)null, 48000, Vst3Instrument.MaxBlockFrames), host.Loads.Single());
        Assert.Equal("CLASS-1", instrument.ClassId);
        Assert.Same(host.Created.Single(), instrument.Instance);
    }

    [Fact]
    public void 読み込み_読み込み済みなら読み直さない()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded();
        Assert.True(instrument.EnsureLoaded());
        Assert.Single(host.Loads);
    }

    [Fact]
    public void 読み込み_失敗したら理由を残してfalse()
    {
        var host = new FakeVst3Host { LoadError = new InvalidOperationException("楽器ではない") };
        var instrument = new Vst3Instrument(host, PluginPath, null, null, null);
        Assert.False(instrument.EnsureLoaded());
        Assert.False(instrument.IsLoaded);
        Assert.Contains("楽器ではない", instrument.LastError);
    }

    [Fact]
    public void 読み込み_設定を戻す_戻せなくても使える()
    {
        (Vst3Instrument ok, FakeVst3Host okHost) = Loaded([5]);
        Assert.Equal(new byte[] { 5 }, okHost.Created.Single().LoadedState);
        Assert.Null(ok.LastError);

        (Vst3Instrument ng, _) = Loaded([5], i => i.LoadStateError = new IOException("壊れている"));
        Assert.True(ng.IsLoaded);
        Assert.Contains("壊れている", ng.LastError);
    }

    [Fact]
    public void 読み込み_閉じた後は読み込めない()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded();
        instrument.Dispose();
        Assert.False(instrument.EnsureLoaded());
        Assert.Contains("閉じています", instrument.LastError);
        Assert.Single(host.Loads);
    }

    [Fact]
    public void 読み込み_止まった後は設定を引き継いで読み直し古いものを閉じる()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded(configure: i => i.State = [4, 4]);
        FakeVst3Instance first = host.Created[0];
        first.ProcessError = new InvalidOperationException("落ちた");
        Read(instrument, 8);
        Assert.Contains("落ちた", instrument.LastError);

        Assert.True(instrument.EnsureLoaded());
        Assert.Equal(2, host.Created.Count);
        Assert.True(first.Disposed);
        Assert.Equal(new byte[] { 4, 4 }, host.Created[1].LoadedState);
        Assert.Null(instrument.LastError);
    }

    // ───────────── 設定の取り出し ─────────────

    [Fact]
    public void 設定_未読み込みなら最初の設定_読み込み後はプラグインの設定()
    {
        var instrument = new Vst3Instrument(new FakeVst3Host(), PluginPath, null, null, [9]);
        Assert.Equal(new byte[] { 9 }, instrument.SaveState());
        Assert.True(instrument.EnsureLoaded());
        Assert.Equal(new byte[] { 1, 2, 3 }, instrument.SaveState());
    }

    [Fact]
    public void 設定_取り出せないときは前の設定()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded([9]);
        host.Created[0].SaveError = new IOException("だめ");
        Assert.Equal(new byte[] { 9 }, instrument.SaveState());
        Assert.Contains("だめ", instrument.LastError);
    }

    [Fact]
    public void 設定_保存情報にする()
    {
        (Vst3Instrument instrument, _) = Loaded();
        Vst3PluginReference reference = instrument.ToReference();
        Assert.Equal(PluginPath, reference.Path);
        Assert.Equal("CLASS-1", reference.ClassId);
        Assert.Equal("Synth", reference.Name);
        Assert.Equal(new byte[] { 1, 2, 3 }, reference.GetStateBytes());

        Assert.Null(new Vst3Instrument(new FakeVst3Host(), PluginPath, null, null, null).ToReference().State);
    }

    // ───────────── ノート・操作 ─────────────

    [Fact]
    public void ノート_次のReadの頭でプラグインへ渡して音が出る()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded();
        FakeVst3Instance plugin = host.Created[0];
        Assert.All(Read(instrument, 4), v => Assert.Equal(0f, v));

        instrument.NoteOn(60, 0.5f);
        Assert.Empty(plugin.Events);
        float[] sound = Read(instrument, 4);
        Assert.Equal(new[] { "on 60 0.5" }, plugin.Events);
        Assert.All(sound, v => Assert.Equal(0.25f, v));

        instrument.NoteOff(60);
        Assert.All(Read(instrument, 4), v => Assert.Equal(0f, v));
        Assert.Equal("off 60", plugin.Events[^1]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(128)]
    public void ノート_範囲外の番号は捨てる(int note)
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded();
        instrument.NoteOn(note, 1f);
        instrument.NoteOff(note);
        instrument.SetControl(note, 1f);
        Read(instrument, 4);
        Assert.Empty(host.Created[0].Events);
    }

    [Fact]
    public void ノート_境界の番号と強さの丸め()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded();
        instrument.NoteOn(0, 2f);
        instrument.NoteOn(127, -1f);
        instrument.SetControl(0, 1.5f);
        instrument.SetControl(127, -0.5f);
        Read(instrument, 4);
        Assert.Equal(new[] { "on 0 1", "on 127 0", "cc 0 1", "cc 127 0" }, host.Created[0].Events);
    }

    [Fact]
    public void ノート_全部止めると押している音だけ止める()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded();
        instrument.NoteOn(60, 1f);
        instrument.NoteOn(64, 1f);
        instrument.NoteOff(60);
        instrument.AllNotesOff();
        Read(instrument, 4);
        Assert.Equal(new[] { "on 60 1", "on 64 1", "off 60", "off 64" }, host.Created[0].Events);
        Assert.Empty(host.Created[0].Sounding);
    }

    [Theory]
    [InlineData(0f, "bend 0.5")]
    [InlineData(2f, "bend 1")]
    [InlineData(-2f, "bend 0")]
    [InlineData(1f, "bend 0.75")]
    [InlineData(12f, "bend 1")]
    [InlineData(-12f, "bend 0")]
    public void ノート_ピッチベンドは半音から0から1へ(float semitones, string expected)
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded();
        instrument.SetPitchBend(semitones);
        Read(instrument, 4);
        Assert.Equal(new[] { expected }, host.Created[0].Events);
    }

    [Fact]
    public void ノート_読み込み前に回したものは捨て_回す前に読み込めば届く()
    {
        var host = new FakeVst3Host();
        var instrument = new Vst3Instrument(host, PluginPath, null, null, null);
        instrument.NoteOn(60, 1f);
        Assert.All(Read(instrument, 4), v => Assert.Equal(0f, v));

        // 60 は読み込み前の Read で捨てた。61 は読み込み後の最初の Read で届く
        instrument.NoteOn(61, 1f);
        Assert.True(instrument.EnsureLoaded());
        instrument.AllNotesOff();
        Read(instrument, 4);
        Assert.Equal(new[] { "on 61 1", "off 61" }, host.Created[0].Events);
    }

    [Fact]
    public void ノート_渡せないときは止めて無音()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded(configure: i => i.NoteError = new InvalidOperationException("受け取れない"));
        instrument.NoteOn(60, 1f);
        instrument.NoteOn(62, 1f);
        Assert.All(Read(instrument, 4), v => Assert.Equal(0f, v));
        Assert.Contains("受け取れない", instrument.LastError);
        Assert.Empty(host.Created[0].ProcessedFrames);
    }

    // ───────────── 音を作る（MCC: 入力 0～2 && 出力 1～2、ブロックの大きさ） ─────────────

    [Fact]
    public void 処理_モノラル出力は両方に同じ値()
    {
        (Vst3Instrument instrument, _) = Loaded(configure: i => i.OutputChannels = 1);
        instrument.NoteOn(60, 1f);
        Assert.All(Read(instrument, 4), v => Assert.Equal(0.25f, v));
    }

    [Fact]
    public void 処理_入力のある楽器には無音を渡す()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded(configure: i => i.InputChannels = 2);
        Read(instrument, 4);
        Assert.Equal(new[] { 4 }, host.Created[0].ProcessedFrames);
    }

    [Fact]
    public void 処理_大きいバッファはプラグインのブロックごとに分ける()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded(configure: i => i.MaxBlockFrames = 3);
        Read(instrument, 7);
        Assert.Equal(new[] { 3, 3, 1 }, host.Created[0].ProcessedFrames);
    }

    [Theory]
    [InlineData(-1, 2)]
    [InlineData(3, 2)]
    [InlineData(0, 0)]
    [InlineData(0, 3)]
    public void 処理_対応していないチャンネル数なら止めて無音(int input, int output)
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded(configure: i =>
        {
            i.InputChannels = input;
            i.OutputChannels = output;
        });
        instrument.NoteOn(60, 1f);
        Assert.All(Read(instrument, 4), v => Assert.Equal(0f, v));
        Assert.Contains("チャンネル数", instrument.LastError);
        Assert.Empty(host.Created[0].ProcessedFrames);
    }

    [Fact]
    public void 処理_ブロックが0なら止めて無音()
    {
        (Vst3Instrument instrument, _) = Loaded(configure: i => i.MaxBlockFrames = 0);
        Assert.All(Read(instrument, 4), v => Assert.Equal(0f, v));
        Assert.Contains("フレーム数", instrument.LastError);
    }

    [Fact]
    public void 処理_エラーなら止めて無音_以後は回さない()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded(configure: i => i.ProcessError = new InvalidOperationException("落ちた"));
        instrument.NoteOn(60, 1f);
        Assert.All(Read(instrument, 4), v => Assert.Equal(0f, v));
        Assert.Contains("落ちた", instrument.LastError);
        host.Created[0].ProcessError = null;
        Read(instrument, 4);
        Assert.Empty(host.Created[0].ProcessedFrames);
    }

    // ───────────── 閉じる ─────────────

    [Fact]
    public void 閉じる_設定を残してプラグインを閉じる_2回目は何もしない()
    {
        (Vst3Instrument instrument, FakeVst3Host host) = Loaded(configure: i => i.State = [6]);
        instrument.Dispose();
        Assert.True(host.Created[0].Disposed);
        Assert.False(instrument.IsLoaded);
        Assert.Equal(new byte[] { 6 }, instrument.SaveState());
        instrument.Dispose();
        instrument.NoteOn(60, 1f);
        Assert.All(Read(instrument, 4), v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 閉じる_読み込む前でも閉じられる()
    {
        var instrument = new Vst3Instrument(new FakeVst3Host(), PluginPath, null, null, null);
        instrument.Dispose();
        Assert.Null(instrument.SaveState());
    }

    // ───────────── 保存情報 ─────────────

    [Fact]
    public void 保存情報_使えるか_写し_見つかったものから作る()
    {
        Assert.False(new Vst3PluginReference().IsValid);
        Assert.False(new Vst3PluginReference { Path = " " }.IsValid);
        var reference = new Vst3PluginReference { Path = PluginPath, ClassId = "C", Name = "N", State = "AQI=" };
        Assert.True(reference.IsValid);
        Vst3PluginReference copy = reference.Clone();
        Assert.NotSame(reference, copy);
        Assert.Equal((PluginPath, "C", "N", "AQI="), (copy.Path, copy.ClassId, copy.Name, copy.State));

        Vst3PluginReference found = Vst3PluginReference.From(new Vst3PluginInfo(PluginPath, "見つけた"));
        Assert.Equal((PluginPath, (string?)null, "見つけた", (string?)null), (found.Path, found.ClassId, found.Name, found.State));
        Assert.Throws<ArgumentNullException>(() => Vst3PluginReference.From(null!));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("%%壊れている%%", null)]
    [InlineData("AQI=", new byte[] { 1, 2 })]
    public void 保存情報_設定の読み書き(string? state, byte[]? expected)
    {
        Assert.Equal(expected, Vst3PluginReference.DecodeState(state));
        var reference = new Vst3PluginReference { State = state };
        Assert.Equal(expected, reference.GetStateBytes());
    }

    [Fact]
    public void 保存情報_設定を書く_nullなら消す()
    {
        var reference = new Vst3PluginReference();
        reference.SetStateBytes([1, 2]);
        Assert.Equal("AQI=", reference.State);
        reference.SetStateBytes(null);
        Assert.Null(reference.State);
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

}
