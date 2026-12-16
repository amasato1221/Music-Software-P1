using MusicSoftware.Recorder.Effects;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Recorder.ViewModels;
using NAudio.Wave;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Recorder.Tests;

/// <summary>RecorderViewModel の VST3 プラグイン（探す・追加・画面・モニター・プリセット）のテスト（テスト仕様書 3.11）。</summary>
public class ViewModelVst3Tests : ViewModelTestBase
{
    private readonly FakeVst3Host _host = new();

    public ViewModelVst3Tests()
    {
        Env.Vst3Host = _host;
        _host.Installed.Add(new Vst3PluginInfo(@"C:\VST3\A.vst3", "A"));
        _host.Installed.Add(new Vst3PluginInfo(@"C:\VST3\TONE3000.vst3", "TONE3000"));
    }

    private RecorderViewModel CreateActive()
    {
        RecorderViewModel vm = Create();
        vm.Activate();
        return vm;
    }

    private static EffectViewModel AddPlugin(RecorderViewModel vm, string name = "TONE3000")
    {
        vm.SelectedVst3Plugin = vm.Vst3Plugins.Single(p => p.Name == name);
        vm.AddVst3Command.Execute(null);
        return vm.Effects.Last();
    }

    // ───────────── 探す ─────────────

    [Fact]
    public void 探す_使えない環境では探さず_ボタンも使えない()
    {
        Env.Vst3Host = UnsupportedVst3Host.Instance;
        RecorderViewModel vm = CreateActive();
        Assert.False(vm.IsVst3Available);
        Assert.False(vm.RescanVst3Command.CanExecute(null));
        Assert.Empty(vm.Vst3Plugins);
        Assert.Null(vm.SelectedVst3Plugin);
        Assert.False(vm.AddVst3Command.CanExecute(null));
        Assert.Equal(0, _host.ScanCount);
    }

    [Fact]
    public void 探す_初めて開いたときに1回だけ探し_先頭を選ぶ()
    {
        RecorderViewModel vm = Create();
        Assert.Equal(0, _host.ScanCount);   // 作っただけでは探さない
        vm.Activate();
        vm.Deactivate();
        vm.Activate();
        Assert.Equal(1, _host.ScanCount);
        Assert.True(vm.IsVst3Available);
        Assert.True(vm.RescanVst3Command.CanExecute(null));
        Assert.Equal(new[] { "A", "TONE3000" }, vm.Vst3Plugins.Select(p => p.Name));
        Assert.Equal("A", vm.SelectedVst3Plugin!.Name);
        Assert.True(vm.AddVst3Command.CanExecute(null));
        Assert.DoesNotContain(Env.Status.Messages, m => m.Contains("VST3"));   // 自動のときは知らせない
    }

    [Fact]
    public void 探し直す_選んでいたものが残っていれば選んだまま_結果を知らせる()
    {
        RecorderViewModel vm = CreateActive();
        vm.SelectedVst3Plugin = vm.Vst3Plugins[1];
        _host.Installed.Insert(0, new Vst3PluginInfo(@"C:\VST3\0.vst3", "0"));
        vm.RescanVst3Command.Execute(null);
        Assert.Equal(2, _host.ScanCount);
        Assert.Equal("TONE3000", vm.SelectedVst3Plugin!.Name);
        Assert.Equal("VST3 プラグインが 3 個見つかりました。", Env.Status.Messages.Last());
    }

    [Fact]
    public void 探し直す_選んでいたものがなくなれば先頭_何もなければ未選択で知らせる()
    {
        RecorderViewModel vm = CreateActive();
        vm.SelectedVst3Plugin = vm.Vst3Plugins[1];
        _host.Installed.RemoveAt(1);
        vm.RescanVst3Command.Execute(null);
        Assert.Equal("A", vm.SelectedVst3Plugin!.Name);

        _host.Installed.Clear();
        vm.RescanVst3Command.Execute(null);
        Assert.Empty(vm.Vst3Plugins);
        Assert.Null(vm.SelectedVst3Plugin);
        Assert.False(vm.AddVst3Command.CanExecute(null));
        Assert.Contains("見つかりませんでした", Env.Status.Messages.Last());
    }

    [Fact]
    public void 探す_失敗しても空の一覧にしてログに残す()
    {
        _host.ScanError = new UnauthorizedAccessException("読めない");
        RecorderViewModel vm = CreateActive();
        Assert.Empty(vm.Vst3Plugins);
        Assert.Contains(Env.Logger.Messages, m => m.Contains("VST3 プラグインを探せませんでした"));
    }

    // ───────────── 追加 ─────────────

    [Fact]
    public void 追加_入力の周波数で読み込んで末尾に追加し選ぶ()
    {
        Env.Input.ForcedFormat = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        RecorderViewModel vm = CreateActive();   // 開くと入力を開く
        int before = vm.Effects.Count;
        EffectViewModel added = AddPlugin(vm);
        Assert.Equal(before + 1, vm.Effects.Count);
        Assert.Same(added, vm.SelectedEffect);
        Assert.True(added.IsPlugin);
        Assert.Equal("TONE3000", added.Name);
        Assert.Equal(44100, _host.Loads.Single().SampleRate);
        Assert.Null(_host.Loads[0].ClassId);
        Assert.True(((Vst3Effect)added.Effect).IsLoaded);
    }

    [Fact]
    public void 追加_入力を開いていなければ選んでいる周波数で読み込む()
    {
        Env.Input.StartError = new InvalidOperationException("デバイスなし");
        RecorderViewModel vm = CreateActive();
        vm.SelectedSampleRate = 44100;
        AddPlugin(vm);
        Assert.Equal(44100, _host.Loads.Single().SampleRate);
    }

    [Fact]
    public void 追加_読み込めなければ追加せずエラーを出す()
    {
        RecorderViewModel vm = CreateActive();
        int before = vm.Effects.Count;
        _host.LoadError = new InvalidOperationException("楽器です");
        AddPlugin(vm);
        Assert.Equal(before, vm.Effects.Count);
        Assert.Equal(("VST3 プラグイン", "「TONE3000」を読み込めませんでした。\n読み込めませんでした: 楽器です"), Env.Dialogs.Errors.Single());
        Assert.Contains(Env.Logger.Messages, m => m.Contains("楽器です"));
    }

    [Fact]
    public void 削除_外したプラグインは閉じる()
    {
        RecorderViewModel vm = CreateActive();
        EffectViewModel added = AddPlugin(vm);
        vm.RemoveEffectCommand.Execute(added);
        Assert.True(_host.Created.Single().Disposed);
    }

    // ───────────── プラグイン画面 ─────────────

    [Fact]
    public void 画面_VST3のときだけ押せる()
    {
        RecorderViewModel vm = CreateActive();
        EffectViewModel plugin = AddPlugin(vm);
        Assert.True(vm.OpenPluginEditorCommand.CanExecute(plugin));
        Assert.False(vm.OpenPluginEditorCommand.CanExecute(vm.Effects[0]));
        Assert.False(vm.OpenPluginEditorCommand.CanExecute(null));
    }

    [Fact]
    public void 画面_開く()
    {
        RecorderViewModel vm = CreateActive();
        EffectViewModel plugin = AddPlugin(vm);
        vm.OpenPluginEditorCommand.Execute(plugin);
        (IVst3PluginInstance instance, string title) = _host.Editors.Single();
        Assert.Same(_host.Created.Single(), instance);
        Assert.Equal("TONE3000", title);
        Assert.Empty(Env.Dialogs.Errors);
    }

    [Fact]
    public void 画面_画面がないプラグインならステータスバーで知らせる()
    {
        RecorderViewModel vm = CreateActive();
        EffectViewModel plugin = AddPlugin(vm);
        _host.EditorResult = false;
        vm.OpenPluginEditorCommand.Execute(plugin);
        Assert.Equal("「TONE3000」には設定画面がありません。", Env.Status.Messages.Last());
    }

    [Fact]
    public void 画面_開けなければエラーを出しアプリは落とさない()
    {
        RecorderViewModel vm = CreateActive();
        EffectViewModel plugin = AddPlugin(vm);
        _host.EditorError = new InvalidOperationException("HWND");
        vm.OpenPluginEditorCommand.Execute(plugin);
        Assert.Equal(("VST3 プラグイン", FailureExplainer.Compose("「TONE3000」の画面を開けませんでした。", _host.EditorError)), Env.Dialogs.Errors.Single());
        Assert.Contains(Env.Logger.Messages, m => m.Contains("プラグインの画面を開けませんでした"));
    }

    [Fact]
    public void 画面_未読み込みなら読み込んでから開き_読み込めなければエラーと問題の表示()
    {
        Env.Settings.Save("recorder", new RecorderSettings
        {
            Effects = [new EffectState { Type = Vst3Effect.Id, PluginPath = @"C:\VST3\TONE3000.vst3", PluginName = "TONE3000" }],
        });
        RecorderViewModel vm = CreateActive();
        EffectViewModel plugin = vm.Effects.Single();
        Assert.Empty(_host.Loads);   // 開いただけでは読み込まない

        _host.LoadError = new FileNotFoundException("消えた");
        vm.OpenPluginEditorCommand.Execute(plugin);
        Assert.Equal("「TONE3000」を読み込めませんでした。\n読み込めませんでした: 消えた", Env.Dialogs.Errors.Single().Message);
        Assert.Empty(_host.Editors);
        Assert.True(plugin.HasStatus);

        _host.LoadError = null;
        vm.OpenPluginEditorCommand.Execute(plugin);
        Assert.Single(_host.Editors);
        Assert.False(plugin.HasStatus);
    }

    // ───────────── モニター ─────────────

    [Fact]
    public void モニター_ONにするとモニターの周波数で読み込み_エフェクトがかかる()
    {
        Env.Settings.Save("recorder", new RecorderSettings
        {
            Effects = [new EffectState { Type = Vst3Effect.Id, PluginPath = @"C:\VST3\TONE3000.vst3" }],
        });
        Env.Input.ForcedFormat = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        RecorderViewModel vm = CreateActive();
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        Assert.True(vm.IsMonitorOn);
        Assert.Equal(44100, _host.Loads.Single().SampleRate);
        Assert.DoesNotContain(Env.Status.Messages, m => m.Contains("素通し"));

        Env.Input.Raise([1f, 1f, 1f, 1f]);
        ISampleProvider monitor = Env.Output.Sources.Values.Single();
        float[] buffer = new float[4];
        monitor.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(0.5f, v));
    }

    [Fact]
    public void モニター_読み込めないプラグインは素通しにしてステータスバーで知らせる()
    {
        Env.Settings.Save("recorder", new RecorderSettings
        {
            Effects = [new EffectState { Type = Vst3Effect.Id, PluginPath = @"C:\VST3\X.vst3", PluginName = "X" }],
        });
        _host.LoadError = new FileNotFoundException("ない");
        RecorderViewModel vm = CreateActive();
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        Assert.True(vm.IsMonitorOn);
        Assert.Equal("VST3 プラグインを読み込めなかったため素通しにしています: X: 読み込めませんでした: ない", Env.Status.Messages.Last());
        Assert.True(vm.Effects.Single().HasStatus);
    }

    // ───────────── プリセット・設定 ─────────────

    [Fact]
    public void プリセット_VST3の設定ごと保存し_モニター中に読み込むとすぐ読み込む()
    {
        RecorderViewModel vm = CreateActive();
        AddPlugin(vm);
        _host.Created[0].State = [42];
        vm.PresetName = "アンプ";
        vm.SavePresetCommand.Execute(null);

        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        vm.SelectedPreset = "アンプ";
        vm.LoadPresetCommand.Execute(null);

        Assert.True(_host.Created[0].Disposed);   // 置き換えた古いものは閉じる
        FakeVst3Instance loaded = _host.Created.Last();
        Assert.Equal(new byte[] { 42 }, loaded.LoadedState);
        Assert.False(loaded.Disposed);
    }

    [Fact]
    public void プリセット_モニターOFFで読み込んでもまだ読み込まない()
    {
        RecorderViewModel vm = CreateActive();
        AddPlugin(vm);
        vm.PresetName = "アンプ";
        vm.SavePresetCommand.Execute(null);
        vm.SelectedPreset = "アンプ";
        vm.LoadPresetCommand.Execute(null);
        Assert.Single(_host.Loads);
        Assert.False(((Vst3Effect)vm.Effects.Last().Effect).IsLoaded);
    }

    [Fact]
    public void 終了_プラグインを閉じても設定は保存できる()
    {
        RecorderViewModel vm = CreateActive();
        AddPlugin(vm);
        _host.Created[0].State = [8, 8];
        vm.Dispose();
        Assert.True(_host.Created[0].Disposed);

        vm.SaveState();
        RecorderSettings saved = Env.Settings.Load<RecorderSettings>("recorder");
        EffectState state = saved.Effects!.Last();
        Assert.Equal(Vst3Effect.Id, state.Type);
        Assert.Equal(Convert.ToBase64String([8, 8]), state.PluginState);
    }
}
