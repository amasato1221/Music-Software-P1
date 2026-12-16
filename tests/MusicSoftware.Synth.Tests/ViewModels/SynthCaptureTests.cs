using MusicSoftware.Audio.Plugins;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Tests.ViewModels;

/// <summary>
/// 「いま弾いた演奏を残す」と WAV の録音（<see cref="SynthCaptureViewModel"/>、Issue #187）のテスト。
/// 複合条件の表はテスト仕様書（シンセ）の M-32。
/// </summary>
public sealed class SynthCaptureTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly SynthEngine _engine = new();
    private readonly FakeTrackSink _sink = new();
    private readonly FakeNavigator _nav = new();
    private readonly AudioSendService _audioSend = new();

    public void Dispose() => _dir.Dispose();

    private string RecordingFolder => Path.Combine(_dir.Path, "rec");

    private SynthViewModel Create(SynthPluginViewModel? plugin = null) =>
        new(_engine, new PresetRepository(Path.Combine(_dir.Path, "presets")), _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null, plugin,
            new SynthSendTargets(_sink, _nav, _audioSend, RecordingFolder));

    private static void Play(SynthViewModel vm, int note)
    {
        vm.PressKey(note);
        vm.ReleaseKey(note);
    }

    private void Pump(int frames = 4800) => _engine.Read(new float[frames * 2]);

    // ---- 演奏を残す ----

    [Fact]
    public void 残す_弾いた音を同じ音色の新しいトラックで送り_シーケンサーへ切り替える()
    {
        SynthViewModel vm = Create();
        Assert.True(vm.Capture.CanKeepPhrase);
        Assert.True(vm.Capture.KeepPhraseCommand.CanExecute(null));
        Play(vm, 60);
        Play(vm, 64);
        Assert.Equal(2, vm.Capture.Phrases.Count);

        vm.Capture.KeepPhraseCommand.Execute(null);

        TrackImportRequest request = Assert.Single(_sink.Requests);
        Assert.Equal(SynthCaptureViewModel.SourceName, request.SourceName);
        Assert.Equal(vm.ArpTempo, request.Tempo);
        var track = Assert.IsType<NoteTrackImport>(Assert.Single(request.Tracks));
        Assert.Equal($"シンセ：{BuiltInPresets.DefaultName}", track.Name);
        Assert.Equal(BuiltInPresets.DefaultName, track.InstrumentPreset);
        Assert.False(track.IsDrum);
        Assert.Equal(new[] { 60, 64 }, track.Notes.Select(n => n.Note));
        Assert.Equal(0, track.Notes[0].StartBeat);
        Assert.Equal(new[] { ModeIds.Sequencer }, _nav.SwitchedTo);
        Assert.Empty(_s.Dialogs.SaveQuestions);
    }

    [Fact]
    public void 残す_コード演奏は鳴らした構成音を残す()
    {
        SynthViewModel vm = Create();
        vm.ChordEnabled = true;
        Play(vm, 60);
        vm.Capture.KeepPhrase();
        var track = (NoteTrackImport)_sink.Requests[0].Tracks[0];
        Assert.Equal(new[] { 60, 64, 67 }, track.Notes.Select(n => n.Note));
    }

    [Fact]
    public void 残す_まだ弾いていなければ案内して何も送らない()
    {
        SynthViewModel vm = Create();
        vm.Capture.KeepPhrase();
        Assert.Empty(_sink.Requests);
        Assert.Contains("まだ演奏がありません", _s.Status.Messages[^1]);
    }

    [Fact]
    public void 残す_シーケンサーがなければ押せない_送り先を渡さないときも同じ()
    {
        _sink.Accept = false;
        Assert.False(Create().Capture.KeepPhraseCommand.CanExecute(null));
        var vm = new SynthViewModel(_engine, new PresetRepository(_dir.Path), _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null);
        Assert.False(vm.Capture.CanKeepPhrase);
    }

    [Fact]
    public void 残す_シーケンサーが受け取れなかったら理由を出して切り替えない()
    {
        _sink.Succeed = false;
        SynthViewModel vm = Create();
        Play(vm, 60);
        vm.Capture.KeepPhrase();
        Assert.Equal("上限を超えました", _s.Status.Messages[^1]);
        Assert.Empty(_nav.SwitchedTo);
    }

    // 編集中のときの確認：取りやめる条件「キャンセル または（保存する かつ 保存できなかった）」（表 M-32）
    [Theory]
    [InlineData(SaveChoice.Cancel, null, false, null)]                 // 真・－・－：やめる
    [InlineData(SaveChoice.Save, null, false, null)]                   // 偽・真・真：名前の入力をやめた → 保存できない
    [InlineData(SaveChoice.Save, "わたしの音", true, "わたしの音")]   // 偽・真・偽：保存して、その名前で送る
    [InlineData(SaveChoice.DontSave, null, true, "初期設定")]          // 偽・偽・－：保存済みの音で送る
    public void 残す_編集中なら保存してから送るか確かめる(SaveChoice choice, string? newName, bool sent, string? preset)
    {
        SynthViewModel vm = Create();
        vm.PresetNamePrompt = _ => newName;
        vm.FilterCutoff = 1234;
        Assert.True(vm.IsModified);
        Play(vm, 60);
        _s.Dialogs.SaveAnswers.Enqueue(choice);

        vm.Capture.KeepPhrase();

        Assert.Contains("編集中", Assert.Single(_s.Dialogs.SaveQuestions));
        Assert.Equal(sent, _sink.Requests.Count == 1);
        if (sent)
        {
            Assert.Equal(preset, ((NoteTrackImport)_sink.Requests[0].Tracks[0]).InstrumentPreset);
        }
    }

    [Fact]
    public void 残す_名前の入力がない画面では保存できず送らない()
    {
        SynthViewModel vm = Create();
        vm.FilterCutoff = 1234;
        Play(vm, 60);
        _s.Dialogs.SaveAnswers.Enqueue(SaveChoice.Save);
        vm.Capture.KeepPhrase();
        Assert.Empty(_sink.Requests);
    }

    [Fact]
    public void 残す_VST3楽器を使っているときは内蔵の音色で作ったと知らせる_録音はしない()
    {
        var host = new FakeVst3Host();
        host.Installed.Add(new Vst3PluginInfo(@"C:\VST3\Synth.vst3", "Synth"));
        var plugin = new SynthPluginViewModel(host, source => _s.AudioOutput.AddSource(source, "VST3"), _s.Status, null);
        plugin.UseCommand.Execute(null);
        Assert.True(plugin.IsUsing);
        SynthViewModel vm = Create(plugin);
        Play(vm, 60);
        vm.Capture.KeepPhrase();
        Assert.Single(_sink.Requests);
        Assert.Contains("VST3 楽器の音色は送れない", _s.Status.Messages[^1]);

        vm.Capture.StartRecording();
        Assert.False(vm.Capture.IsRecording);
        Assert.Contains("VST3 楽器の音は録れません", _s.Status.Messages[^1]);
    }

    // ---- 音を録る ----

    [Fact]
    public void 録る_押すと録り始め_もう一度押すと止めて保存し_送れるようになる()
    {
        SynthViewModel vm = Create();
        SynthCaptureViewModel c = vm.Capture;
        var changed = new List<string?>();
        c.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(c.IsRecording);
        Assert.Equal("⏺ 音を録る", c.RecordButtonText);
        Assert.False(c.HasRecording);

        c.RecordCommand.Execute(null);
        Assert.True(c.IsRecording);
        Assert.Equal("■ 録音を止める", c.RecordButtonText);
        Assert.Contains(nameof(SynthCaptureViewModel.IsRecording), changed);
        c.StartRecording();            // 録音中は何もしない
        _engine.SetPatch(new SynthPatch { AmpAttack = 0.001 });
        vm.PressKey(60);
        Pump();
        vm.ReleaseKey(60);
        Pump();

        c.RecordCommand.Execute(null);
        Assert.False(c.IsRecording);
        Assert.True(c.HasRecording);
        Assert.Contains(nameof(SynthCaptureViewModel.HasRecording), changed);
        string path = c.LastRecordingPath!;
        Assert.True(File.Exists(path));
        Assert.StartsWith(RecordingFolder, path);
        Assert.Matches(@"シンセ_\d{8}_\d{6}\.wav$", path);
        Assert.Contains("録音を保存しました", _s.Status.Messages[^1]);
        Assert.Null(_engine.Tap);
        c.StopRecording();              // 録音中でなければ何もしない
    }

    [Fact]
    public void 録る_音が入っていなければ保存しない()
    {
        SynthViewModel vm = Create();
        vm.Capture.StartRecording();
        Pump();
        vm.Capture.StopRecording();
        Assert.False(vm.Capture.HasRecording);
        Assert.Contains("音が入っていなかった", _s.Status.Messages[^1]);
    }

    [Fact]
    public void 録る_保存先を作れなければ始めない()
    {
        // 保存先の場所にファイルがあるとフォルダを作れない
        Directory.CreateDirectory(_dir.Path);
        File.WriteAllText(RecordingFolder, "x");
        SynthViewModel vm = Create();
        vm.Capture.StartRecording();
        Assert.False(vm.Capture.IsRecording);
        Assert.Contains("録音を始められませんでした", Assert.Single(_s.Dialogs.Errors));
    }

    private SynthCaptureViewModel CreateCapture(SynthAudioRecorder recorder, ISynthSoundInfo? sound = null) =>
        new(_engine, new SynthSendTargets(_sink, _nav, _audioSend, RecordingFolder), _s.Dialogs, _s.Status,
            sound ?? new FakeSound(), recorder, () => new DateTime(2026, 12, 15, 9, 8, 7));

    [Fact]
    public void 録る_書き込みに失敗したらエラーを出す_捨てた音があれば知らせる()
    {
        FailStream? stream = null;
        var broken = new SynthAudioRecorder(p => stream = new FailStream(new FileStream(p, FileMode.Create)));
        SynthCaptureViewModel c = CreateCapture(broken);
        c.StartRecording();
        Assert.True(File.Exists(Path.Combine(RecordingFolder, "シンセ_20261215_090807.wav")));
        stream!.Armed = true;
        broken.Write(new float[] { 0.5f, 0.5f });
        Thread.Sleep(50);
        c.StopRecording();
        Assert.False(c.IsRecording);
        Assert.Contains("録音を保存できませんでした", Assert.Single(_s.Dialogs.Errors));
        Assert.Contains("こわれた", _s.Dialogs.Errors[0]);
    }

    [Fact]
    public void 録る_捨てた音があれば保存のメッセージで知らせる()
    {
        var gate = new ManualResetEventSlim(false);
        SlowStream? stream = null;
        var slow = new SynthAudioRecorder(p => stream = new SlowStream(new FileStream(p, FileMode.Create), gate));
        SynthCaptureViewModel c = CreateCapture(slow);
        c.StartRecording();
        stream!.Armed = true;
        for (int i = 0; i < SynthAudioRecorder.MaxQueuedChunks + 10; i++)
        {
            slow.Write(new float[] { 0.5f, 0.5f });
        }

        gate.Set();
        c.StopRecording();
        Assert.Contains("一部の音が抜けています", _s.Status.Messages[^1]);
        Assert.EndsWith("シンセ_20261215_090807.wav", c.LastRecordingPath);
    }

    [Fact]
    public void 録る_Disposeで録音中なら止めて保存する()
    {
        SynthViewModel vm = Create();
        vm.Capture.StartRecording();
        _engine.SetPatch(new SynthPatch { AmpAttack = 0.001 });
        vm.PressKey(60);
        Pump();
        vm.Capture.Dispose();
        Assert.False(vm.Capture.IsRecording);
        Assert.True(vm.Capture.HasRecording);
    }

    [Fact]
    public void 送る_録った音を送り先へ送れる_録音中なら止めてから送る()
    {
        SynthViewModel vm = Create();
        IReadOnlyList<AudioSendMenuItem> none = vm.Capture.CreateSendMenu();
        Assert.Equal(AudioSendService.NoTargetLabel, Assert.Single(none).Label);

        var target = new FakeLoadTarget();
        var router = new AssetLoadRouter(_nav);
        router.Register(target);
        router.Register(new FakeLoadTarget(ModeIds.Synth));
        _audioSend.Router = router;
        IReadOnlyList<AudioSendMenuItem> menu = vm.Capture.CreateSendMenu();
        AudioSendMenuItem item = Assert.Single(menu);   // 自分（シンセ）は出さない
        Assert.False(item.Command.CanExecute(null));    // まだ録っていない

        vm.Capture.StartRecording();
        _engine.SetPatch(new SynthPatch { AmpAttack = 0.001 });
        vm.PressKey(60);
        Pump();
        vm.Capture.StopRecording();
        vm.Capture.StartRecording();                    // 2回目を録っている途中で送る
        vm.PressKey(62);
        Pump();
        Assert.True(item.Command.CanExecute(null));
        item.Command.Execute(null);
        Assert.False(vm.Capture.IsRecording);
        Assert.Equal(vm.Capture.LastRecordingPath, target.Loaded.Single().FilePath);
        Assert.Equal("sampler", _nav.SwitchedTo[^1]);
    }

    [Fact]
    public void 送り先なし_何もしない切替()
    {
        SynthSendTargets none = SynthSendTargets.None();
        Assert.False(none.Tracks.CanImport(TrackImportKind.Notes));
        Assert.Equal(ModeIds.Synth, none.Navigator.CurrentModeId);
        none.Navigator.SwitchTo(ModeIds.Sequencer);
        Assert.Equal(ModeIds.Synth, none.Navigator.CurrentModeId);
        Assert.False(none.AudioSend.IsConnected);
        Assert.EndsWith("シンセ録音", none.RecordingFolder);
    }

    private sealed class FakeSound : ISynthSoundInfo
    {
        public string PresetName => "音";

        public bool IsModified => false;

        public double Tempo => 120;

        public bool IsUsingPlugin => false;

        public bool SaveAsPreset() => true;
    }

    private sealed class FakeLoadTarget(string modeId = "sampler") : IAssetLoadTarget
    {
        public List<AssetReference> Loaded { get; } = new();

        public string ModeId => modeId;

        public string? GetLoadLabel(AssetKind kind) => kind == AssetKind.LongAudio ? "サンプラーのパッドへ" : null;

        public bool LoadAsset(AssetReference asset)
        {
            Loaded.Add(asset);
            return true;
        }
    }

    /// <summary>Armed にしたあとで書き込み・書き出しに失敗するストリーム。</summary>
    private sealed class FailStream(Stream inner) : Stream
    {
        public volatile bool Armed;

        public override bool CanRead => false;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }

        public override void Flush()
        {
            if (Armed)
            {
                throw new IOException("こわれた");
            }

            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Armed)
            {
                throw new IOException("こわれた");
            }

            inner.Write(buffer, offset, count);
        }

        protected override void Dispose(bool disposing)
        {
            inner.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Armed にしたあとは合図まで書き込みを待たせるストリーム。</summary>
    private sealed class SlowStream(Stream inner, ManualResetEventSlim gate) : Stream
    {
        public volatile bool Armed;

        public override bool CanRead => false;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Armed)
            {
                gate.Wait();
            }

            inner.Write(buffer, offset, count);
        }

        protected override void Dispose(bool disposing)
        {
            inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
