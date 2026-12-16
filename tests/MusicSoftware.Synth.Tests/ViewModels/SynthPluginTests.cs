using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Core.Modes;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;
using MusicSoftware.Synth.ViewModels;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Synth.Tests.ViewModels;

/// <summary>シンセ画面の VST3 楽器（SynthPluginViewModel と、SynthViewModel の送り分け・保存）のテスト（シンセテスト仕様書 3.x）。</summary>
public sealed class SynthPluginTests : IDisposable
{
    private const string SynthPath = @"C:\VST3\Synth.vst3";
    private const string OtherPath = @"C:\VST3\Other.vst3";

    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeVst3Host _host = new();
    private readonly SynthEngine _engine = new();

    public SynthPluginTests()
    {
        _host.Installed.Add(new Vst3PluginInfo(SynthPath, "Synth"));
        _host.Installed.Add(new Vst3PluginInfo(OtherPath, "Other"));
        _s.Vst3Host = _host;
    }

    public void Dispose() => _dir.Dispose();

    private SynthPluginViewModel Plugin(Vst3PluginReference? saved = null) =>
        new(_host, source => _s.AudioOutput.AddSource(source, "VST3"), _s.Status, saved);

    private SynthViewModel Synth(SynthPluginViewModel? plugin) =>
        new(_engine, new PresetRepository(_dir.Path), _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null, plugin);

    private static MidiMessage Midi(MidiMessageType type, int d1 = 0, int d2 = 0, int v14 = 0) => new(type, 0, d1, d2, v14, 0);

    /// <summary>楽器へ溜まった操作を渡す（音声スレッドの代わり）。</summary>
    private static void Flush(SynthPluginViewModel plugin) => plugin.Active!.Read(new float[8]);

    // ───────────── 作成・探す ─────────────

    [Fact]
    public void 作成_引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new SynthPluginViewModel(null!, _ => null!, _s.Status, null));
        Assert.Throws<ArgumentNullException>(() => new SynthPluginViewModel(_host, null!, _s.Status, null));
        Assert.Throws<ArgumentNullException>(() => new SynthPluginViewModel(_host, _ => null!, null!, null));
    }

    [Fact]
    public void 作成_使える環境なら探して最初を選ぶ_内蔵シンセのまま()
    {
        using SynthPluginViewModel plugin = Plugin();
        Assert.True(plugin.IsAvailable);
        Assert.Equal(new[] { "Synth", "Other" }, plugin.Plugins.Select(p => p.Name));
        Assert.Equal("Synth", plugin.SelectedPlugin!.Name);
        Assert.False(plugin.IsUsing);
        Assert.Null(plugin.Active);
        Assert.Equal("内蔵シンセを使用中", plugin.ActiveText);
        Assert.True(plugin.UseCommand.CanExecute(null));
        Assert.False(plugin.UseBuiltInCommand.CanExecute(null));
        Assert.False(plugin.OpenEditorCommand.CanExecute(null));
        Assert.Null(plugin.CreateSettings());
        Assert.Empty(_s.Status.Messages);
    }

    [Fact]
    public void 作成_使えない環境なら探さず_前回の楽器も読まない()
    {
        _host.IsAvailable = false;
        using SynthPluginViewModel plugin = Plugin(new Vst3PluginReference { Path = SynthPath });
        Assert.Empty(plugin.Plugins);
        Assert.Equal(0, _host.ScanCount);
        Assert.False(plugin.IsUsing);
        Assert.False(plugin.RescanCommand.CanExecute(null));
        Assert.False(plugin.UseCommand.CanExecute(null));
    }

    [Fact]
    public void 探す_選んでいたものを残す_なければ最初_失敗は知らせる()
    {
        using SynthPluginViewModel plugin = Plugin();
        plugin.SelectedPlugin = plugin.Plugins[1];
        _host.Installed.Insert(0, new Vst3PluginInfo(@"C:\VST3\0.vst3", "0"));
        plugin.RescanCommand.Execute(null);
        Assert.Equal("Other", plugin.SelectedPlugin!.Name);
        Assert.Contains("3 個見つかりました", _s.Status.Messages[^1]);

        _host.Installed.RemoveAt(2);
        plugin.RescanCommand.Execute(null);
        Assert.Equal("0", plugin.SelectedPlugin!.Name);

        _host.ScanError = new IOException("読めない");
        plugin.RescanCommand.Execute(null);
        Assert.Empty(plugin.Plugins);
        Assert.Null(plugin.SelectedPlugin);
        Assert.Contains(_s.Status.Messages, m => m.StartsWith("VST3 プラグインを探せませんでした", StringComparison.Ordinal));
        Assert.Equal("VST3 プラグインが見つかりませんでした。", _s.Status.Messages[^1]);
        Assert.False(plugin.UseCommand.CanExecute(null));
    }

    // ───────────── 使う・戻す（MCC: 読み込める && つなげる） ─────────────

    [Fact]
    public void 使う_読み込んで出力へつなぎ_別のものに替えると前を閉じる()
    {
        using SynthPluginViewModel plugin = Plugin();
        int changed = 0;
        plugin.ActiveChanged += (_, _) => changed++;
        plugin.UseCommand.Execute(null);
        Assert.True(plugin.IsUsing);
        Assert.Equal("VST3: Synth を使用中", plugin.ActiveText);
        Assert.Same(plugin.Active, Assert.Single(_s.AudioOutput.Sources));
        Assert.Equal(Vst3PluginKind.Instrument, _host.LoadKinds.Single());
        Assert.Equal(1, changed);

        plugin.SelectedPlugin = plugin.Plugins[1];
        plugin.UseCommand.Execute(null);
        Assert.Equal("VST3: Other を使用中", plugin.ActiveText);
        Assert.True(_host.Created[0].Disposed);
        Assert.Same(plugin.Active, Assert.Single(_s.AudioOutput.Sources));
        Assert.Equal(2, changed);

        plugin.UseBuiltInCommand.Execute(null);
        Assert.False(plugin.IsUsing);
        Assert.Empty(_s.AudioOutput.Sources);
        Assert.True(_host.Created[1].Disposed);
        Assert.Equal(3, changed);
    }

    [Fact]
    public void 使う_読み込めなければ知らせて今のまま()
    {
        using SynthPluginViewModel plugin = Plugin();
        plugin.UseCommand.Execute(null);
        Vst3Instrument? before = plugin.Active;
        _host.LoadError = new InvalidOperationException("エフェクトです");
        plugin.UseCommand.Execute(null);
        Assert.Same(before, plugin.Active);
        Assert.Contains(_s.Status.Messages, m => m.Contains("エフェクトです"));
    }

    [Fact]
    public void 使う_出力へつなげなければ閉じて今のまま()
    {
        using SynthPluginViewModel plugin = Plugin();
        _s.AudioOutput.Fail = true;
        plugin.UseCommand.Execute(null);
        Assert.False(plugin.IsUsing);
        Assert.True(_host.Created[0].Disposed);
        Assert.Contains(_s.Status.Messages, m => m.Contains("出力へつなげませんでした"));
    }

    [Fact]
    public void 使う_設定を戻せなかったときは知らせて使う()
    {
        _host.Configure = i => i.LoadStateError = new IOException("古い形式");
        using SynthPluginViewModel plugin = Plugin(new Vst3PluginReference { Path = SynthPath, State = "AQI=" });
        Assert.True(plugin.IsUsing);
        Assert.Contains(_s.Status.Messages, m => m.Contains("古い形式"));
    }

    [Fact]
    public void 前回の楽器_設定ごと読み込む_場所が空なら読まない()
    {
        using SynthPluginViewModel plugin = Plugin(new Vst3PluginReference { Path = SynthPath, ClassId = "C", Name = "前回", State = "AQI=" });
        Assert.Equal("VST3: 前回 を使用中", plugin.ActiveText);
        Assert.Equal(new byte[] { 1, 2 }, _host.Created[0].LoadedState);
        Assert.Equal("C", _host.Loads[0].ClassId);

        Vst3PluginReference saved = plugin.CreateSettings()!;
        Assert.Equal((SynthPath, "CLASS-1", "前回"), (saved.Path, saved.ClassId, saved.Name));
        Assert.Equal(new byte[] { 1, 2, 3 }, saved.GetStateBytes());

        using SynthPluginViewModel empty = Plugin(new Vst3PluginReference { Path = "" });
        Assert.False(empty.IsUsing);
    }

    // ───────────── 画面（MCC: 画面がある && 例外なし） ─────────────

    [Fact]
    public void 画面_開く_画面がない_失敗()
    {
        using SynthPluginViewModel plugin = Plugin();
        plugin.UseCommand.Execute(null);
        Assert.True(plugin.OpenEditorCommand.CanExecute(null));
        plugin.OpenEditorCommand.Execute(null);
        Assert.Equal("シンセ - Synth", _host.Editors.Single().Title);

        _host.EditorResult = false;
        plugin.OpenEditorCommand.Execute(null);
        Assert.Contains("Synth には画面がありません。", _s.Status.Messages);

        _host.EditorError = new InvalidOperationException("ウィンドウ失敗");
        plugin.OpenEditorCommand.Execute(null);
        Assert.Contains(_s.Status.Messages, m => m.StartsWith("画面を開けませんでした", StringComparison.Ordinal));
    }

    [Fact]
    public void 閉じる_楽器を外して閉じる_2回目は何もしない()
    {
        SynthPluginViewModel plugin = Plugin();
        plugin.UseCommand.Execute(null);
        plugin.Dispose();
        Assert.Empty(_s.AudioOutput.Sources);
        Assert.True(_host.Created[0].Disposed);
        plugin.Dispose();
        Assert.Equal(1, _s.AudioOutput.Removed);
    }

    // ───────────── シンセ画面からの送り分け ─────────────

    [Fact]
    public void 送り分け_VST3を使っている間は鍵盤とMIDIをVST3へ送る()
    {
        using SynthPluginViewModel plugin = Plugin();
        SynthViewModel vm = Synth(plugin);
        Assert.True(vm.ShowPlugin);
        Assert.Same(plugin, vm.Plugin);
        plugin.UseCommand.Execute(null);

        vm.PressKey(60);
        vm.HandleMidi(Midi(MidiMessageType.NoteOn, 64, 127));
        vm.HandleMidi(Midi(MidiMessageType.ControlChange, 1, 127));
        vm.HandleMidi(Midi(MidiMessageType.PitchBend, v14: 8192));
        vm.ReleaseKey(60);
        vm.HandleMidi(Midi(MidiMessageType.NoteOff, 64));
        Flush(plugin);
        Assert.Equal(new[] { "on 60 0.8", "on 64 1", "cc 1 1", "bend 1", "off 60", "off 64" }, _host.Created[0].Events);

        // 内蔵シンセは鳴っていない
        Assert.Equal(0, _engine.ActiveVoiceCount);
    }

    [Fact]
    public void 送り分け_内蔵に戻すと内蔵シンセへ送り_鳴っていた音は止める()
    {
        using SynthPluginViewModel plugin = Plugin();
        SynthViewModel vm = Synth(plugin);
        vm.PressKey(60);
        _engine.Read(new float[2]);
        Assert.Equal(1, _engine.ActiveVoiceCount);

        plugin.UseCommand.Execute(null);
        vm.PressKey(62);
        Flush(plugin);
        Assert.Equal(new[] { "on 62 0.8" }, _host.Created[0].Events);

        plugin.UseBuiltInCommand.Execute(null);
        vm.PressKey(64);
        _engine.Read(new float[2]);
        Assert.True(_engine.ActiveVoiceCount >= 1);
    }

    [Fact]
    public void 送り分け_欄がなければ出さない_使えなければ出さない()
    {
        Assert.False(Synth(null).ShowPlugin);
        Assert.Null(Synth(null).CreateSettings().Vst3Instrument);
        _host.IsAvailable = false;
        using SynthPluginViewModel plugin = Plugin();
        Assert.False(Synth(plugin).ShowPlugin);
    }

    [Fact]
    public void 保存_使っているVST3を設定に残す()
    {
        using SynthPluginViewModel plugin = Plugin();
        SynthViewModel vm = Synth(plugin);
        Assert.Null(vm.CreateSettings().Vst3Instrument);
        plugin.UseCommand.Execute(null);
        Assert.Equal(SynthPath, vm.CreateSettings().Vst3Instrument!.Path);
    }

    // ───────────── モード本体 ─────────────

    [Fact]
    public void モード_前回のVST3をつなぎ_閉じると外す()
    {
        _s.Settings.Values[ModeIds.Synth] = new SynthSettings { Vst3Instrument = new Vst3PluginReference { Path = SynthPath, Name = "Synth" } };
        var module = new SynthModeModule(_s.CreateContext(), new PresetRepository(_dir.Path));
        Assert.True(module.SynthViewModel.Plugin!.IsUsing);
        Assert.Equal(2, _s.AudioOutput.Sources.Count);
        module.SaveState();
        Assert.Equal(SynthPath, ((SynthSettings)_s.Settings.Values[ModeIds.Synth]).Vst3Instrument!.Path);
        module.Dispose();
        Assert.Empty(_s.AudioOutput.Sources);
        Assert.True(_host.Created[0].Disposed);
    }
}
