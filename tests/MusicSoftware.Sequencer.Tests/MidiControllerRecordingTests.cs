using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Recording;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using NAudio.Midi;
using MidiMessage = MusicSoftware.Audio.Midi.MidiMessage;
using NoteEvent = MusicSoftware.Sequencer.Model.NoteEvent;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// MIDI キーボードのペダル（CC64）・ピッチベンド・モジュレーション（CC1）の記録・再生・MIDI ファイルの読み書き（Issue #165）のテスト。
/// テンポ 120 では 1 ティック＝50 サンプル。
/// </summary>
public sealed class MidiControllerRecordingTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    private static AutomationPoint P(long tick, double value) => new(tick, value);

    private static MidiMessage Cc(int controller, int value) => new(MidiMessageType.ControlChange, 0, controller, value, 0, 0);

    private static MidiMessage Bend(int value14) => new(MidiMessageType.PitchBend, 0, 0, 0, value14, 0);

    private void ReadTicks(long ticks) => Vm.Player.Read(new float[ticks * 50 * 2]);

    // ───── 値の変換（MidiControllerLanes） ─────

    [Theory]
    [InlineData(MidiControllerLanes.Sustain, true)]
    [InlineData(MidiControllerLanes.PitchBend, true)]
    [InlineData(MidiControllerLanes.Modulation, true)]
    [InlineData(AutomationParameters.Volume, false)]
    [InlineData(null, false)]
    public void 変換_楽器へ送るレーンか(string? id, bool expected) => Assert.Equal(expected, MidiControllerLanes.IsMidiLane(id));

    [Theory]
    [InlineData(64, 63, 0.0)]
    [InlineData(64, 64, 1.0)]
    [InlineData(1, 127, 1.0)]
    [InlineData(1, 0, 0.0)]
    [InlineData(1, 200, 1.0)]
    public void 変換_コントロールの値をレーンの値に(int controller, int value, double expected) =>
        Assert.Equal(expected, MidiControllerLanes.FromControl(controller, value), 6);

    [Theory]
    [InlineData(MidiControllerLanes.Sustain, 0.5, 127)]
    [InlineData(MidiControllerLanes.Sustain, 0.49, 0)]
    [InlineData(MidiControllerLanes.Modulation, 0.5, 64)]
    [InlineData(MidiControllerLanes.Modulation, 2.0, 127)]
    public void 変換_レーンの値をコントロールの値に(string id, double value, int expected) =>
        Assert.Equal(expected, MidiControllerLanes.ToControl(id, value));

    [Fact]
    public void 変換_ピッチベンドは中央0で往復する_範囲外は丸める()
    {
        Assert.Equal(0.5, MidiControllerLanes.FromPitchBend(0), 6);
        Assert.Equal(0, MidiControllerLanes.FromPitchBend(-8192), 6);
        Assert.Equal(0, MidiControllerLanes.FromPitchBend(-99999), 6);
        foreach (int v in new[] { -8192, -4096, 0, 4096, 8191 })
        {
            Assert.Equal(v, MidiControllerLanes.ToPitchBend(MidiControllerLanes.FromPitchBend(v)));
        }

        Assert.Equal(8191, MidiControllerLanes.ToPitchBend(1));
        Assert.Equal(1f, MidiControllerLanes.ToSemitones(MidiControllerLanes.FromPitchBend(4096)), 3);
        Assert.Equal(-2f, MidiControllerLanes.ToSemitones(0), 3);
    }

    [Fact]
    public void 変換_表示()
    {
        Assert.Equal("踏む", MidiControllerLanes.FormatSustain(1));
        Assert.Equal("離す", MidiControllerLanes.FormatSustain(0));
        Assert.Equal("+1.0", MidiControllerLanes.FormatPitchBend(MidiControllerLanes.FromPitchBend(4096)));
        Assert.Equal("-2.0", MidiControllerLanes.FormatPitchBend(0));
        Assert.Equal("0.0", MidiControllerLanes.FormatPitchBend(0.5));
        Assert.Equal("50%", MidiControllerLanes.ModulationInfo.Format(0.5));
        Assert.Equal(3, MidiControllerLanes.All.Count);
    }

    [Fact]
    public void 変換_楽器へ送る_戻す()
    {
        var synth = new FakeSynth();
        Assert.Throws<ArgumentNullException>(() => MidiControllerLanes.Apply(null!, MidiControllerLanes.Sustain, 1));
        Assert.Throws<ArgumentNullException>(() => MidiControllerLanes.Reset(null!));
        Assert.True(MidiControllerLanes.Apply(synth, MidiControllerLanes.Sustain, 0.7));
        Assert.Equal(1f, synth.Controls[64]);
        Assert.True(MidiControllerLanes.Apply(synth, MidiControllerLanes.Sustain, 0.2));
        Assert.Equal(0f, synth.Controls[64]);
        Assert.True(MidiControllerLanes.Apply(synth, MidiControllerLanes.PitchBend, 1));
        Assert.Equal(2f, synth.PitchBend, 3);
        Assert.True(MidiControllerLanes.Apply(synth, MidiControllerLanes.Modulation, 0.25));
        Assert.Equal(0.25f, synth.Controls[1]);
        Assert.False(MidiControllerLanes.Apply(synth, AutomationParameters.Volume, 0.25));

        MidiControllerLanes.Apply(synth, MidiControllerLanes.Sustain, 1);
        MidiControllerLanes.Reset(synth);
        Assert.Equal((0f, 0f, 0f), (synth.Controls[64], synth.PitchBend, synth.Controls[1]));
    }

    // ───── 点の並び（ControllerPoints） ─────

    [Fact]
    public void 点_ペダルは段差で_同じ値は置かない_初めが離すなら印だけ()
    {
        var points = new List<AutomationPoint>();
        ControllerPoints.AddStep(points, 10, 0, 0);   // 初め・変わらない → 印だけ
        ControllerPoints.AddStep(points, 20, 0, 0);   // 変わらない → 置かない
        ControllerPoints.AddStep(points, 30, 1, 0);   // 踏む → 段差
        ControllerPoints.AddStep(points, 40, 1, 0);   // 変わらない
        ControllerPoints.AddStep(points, 50, 0, 0);   // 離す → 段差
        Assert.Equal(new[] { P(10, 0), P(30, 0), P(30, 1), P(50, 1), P(50, 0) }, points);

        var first = new List<AutomationPoint>();
        ControllerPoints.AddStep(first, 5, 1, 0);     // 初めから踏む → 段差
        Assert.Equal(new[] { P(5, 0), P(5, 1) }, first);
    }

    [Fact]
    public void 点_続けて変わる値は初めを段差に_同じ位置は置き換える()
    {
        var points = new List<AutomationPoint>();
        ControllerPoints.AddPoint(points, 10, 0.8, 0.5);  // 初め・中央と違う → 段差
        ControllerPoints.AddPoint(points, 10, 0.9, 0.5);  // 同じ位置 → 置き換え
        ControllerPoints.AddPoint(points, 20, 0.6, 0.5);
        Assert.Equal(new[] { P(10, 0.5), P(10, 0.9), P(20, 0.6) }, points);

        var center = new List<AutomationPoint>();
        ControllerPoints.AddPoint(center, 10, 0.5, 0.5);  // 初め・中央と同じ → 1 点
        Assert.Equal(new[] { P(10, 0.5) }, center);
    }

    // ───── 記録（MidiRecorder） ─────

    [Fact]
    public void 記録_録音中でなければ記録しない()
    {
        var r = new MidiRecorder();
        Assert.False(r.Control(64, 127, 0));
        r.PitchBend(4096, 0);
        r.Start(0);
        MidiRecording result = r.Finish(100);
        Assert.Empty(result.Controllers);
        Assert.Empty(result.Notes);
    }

    [Fact]
    public void 記録_ペダルとモジュレーションだけ記録し_ほかの番号は記録しない()
    {
        var r = new MidiRecorder();
        r.Start(100);
        Assert.True(r.Control(64, 127, 200));
        Assert.True(r.Control(64, 0, 300));
        Assert.True(r.Control(1, 127, 250));
        Assert.False(r.Control(7, 100, 260));
        r.NoteOn(60, 100, 200);
        MidiRecording result = r.Finish(400);

        Assert.Equal((100L, 400L), (result.StartTick, result.EndTick));
        Assert.Single(result.Notes);
        Assert.Equal(new[] { P(200, 0), P(200, 1), P(300, 1), P(300, 0) }, result.Controllers[MidiControllerLanes.Sustain]);

        // モジュレーションは止めた位置で 0 に戻す
        Assert.Equal(new[] { P(250, 0), P(250, 1), P(400, 1), P(400, 0) }, result.Controllers[MidiControllerLanes.Modulation]);
        Assert.False(result.Controllers.ContainsKey(MidiControllerLanes.PitchBend));
    }

    [Fact]
    public void 記録_踏んだままのペダル_戻していないピッチベンドは止めた位置で戻す_カウントイン中は0()
    {
        var r = new MidiRecorder();
        r.Start();
        r.Control(64, 127, -500);
        r.PitchBend(8191, 100);
        r.PitchBend(4096, 200);
        MidiRecording result = r.Finish(300);
        Assert.Equal(new[] { P(0, 0), P(0, 1), P(300, 1), P(300, 0) }, result.Controllers[MidiControllerLanes.Sustain]);
        IReadOnlyList<AutomationPoint> bend = result.Controllers[MidiControllerLanes.PitchBend];
        Assert.Equal(P(100, 0.5), bend[0]);
        Assert.Equal(MidiControllerLanes.PitchBendCenter, bend[^1].Value);
        Assert.Equal(300, bend[^1].Tick);
        Assert.False(r.IsRecording);
    }

    [Fact]
    public void 記録_中央に戻したピッチベンドは足さない_止めた位置より後の点はその位置で戻す()
    {
        var r = new MidiRecorder();
        r.Start(0);
        r.PitchBend(4096, 100);
        r.PitchBend(0, 200);
        r.Control(1, 64, 500);
        MidiRecording result = r.Finish(300); // 止めた位置より後の点（500）がある
        Assert.Equal(P(200, 0.5), result.Controllers[MidiControllerLanes.PitchBend][^1]);
        Assert.Equal(P(500, 0), result.Controllers[MidiControllerLanes.Modulation][^1]);
    }

    [Fact]
    public void 記録_なめらかな動きは直線上の点を間引く()
    {
        var r = new MidiRecorder();
        r.Start(0);
        for (int i = 0; i <= 10; i++)
        {
            r.Control(1, i * 10, i * 10);
        }

        MidiRecording result = r.Finish(100);
        Assert.True(result.Controllers[MidiControllerLanes.Modulation].Count < 6);
    }

    // ───── 再生（SequencePlayer） ─────

    private static (SequencePlayer Player, FakeSynth Synth) CreatePlayer(params AutomationLane[] lanes)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Automation.AddRange(lanes);
        var synth = new FakeSynth();
        var player = new SequencePlayer(new TransportClock()) { StopAtEnd = false };
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
        return (player, synth);
    }

    [Fact]
    public void 再生_ペダルとピッチベンドとモジュレーションを楽器へ送り_止めると戻す()
    {
        var sustain = new AutomationLane(MidiControllerLanes.Sustain) { Points = { P(0, 0), P(100, 0), P(100, 1) } };
        var bend = new AutomationLane(MidiControllerLanes.PitchBend) { Points = { P(0, 1) } };
        var mod = new AutomationLane(MidiControllerLanes.Modulation) { Points = { P(0, 0.5) } };
        var (player, synth) = CreatePlayer(sustain, bend, mod);
        player.Start(0);
        player.Read(new float[50 * 50 * 2]);
        Assert.Equal(0f, synth.Controls[64]);
        Assert.Equal(2f, synth.PitchBend, 3);
        Assert.Equal(0.5f, synth.Controls[1]);

        player.Read(new float[100 * 50 * 2]);
        Assert.Equal(1f, synth.Controls[64]);

        player.Stop();
        Assert.Equal((0f, 0f, 0f), (synth.Controls[64], synth.PitchBend, synth.Controls[1]));

        // 止めたあと再び鳴らすと、同じ値でももう一度送る
        player.Start(200);
        player.Read(new float[10 * 50 * 2]);
        Assert.Equal(1f, synth.Controls[64]);
    }

    [Fact]
    public void 再生_同じ値は送り直さない_ミキサーのレーンには渡さない()
    {
        var mod = new AutomationLane(MidiControllerLanes.Modulation) { Points = { P(0, 0.5) } };
        var (player, synth) = CreatePlayer(mod);
        player.Start(0);
        player.Read(new float[10 * 50 * 2]);
        synth.Controls[1] = 0.9f; // 送り直されれば 0.5 に戻る
        player.Read(new float[10 * 50 * 2]);
        Assert.Equal(0.9f, synth.Controls[1]);
    }

    [Fact]
    public void 再生_MIDIのレーンがなければ止めても戻さない()
    {
        var vol = new AutomationLane(AutomationParameters.Volume) { Points = { P(0, 0.5) } };
        var (player, synth) = CreatePlayer(vol);
        player.Start(0);
        player.Read(new float[10 * 50 * 2]);
        player.Stop();
        Assert.False(synth.Controls.ContainsKey(64));
    }

    [Fact]
    public void レーンの一覧_MIDIのトラックだけペダルなどを描ける()
    {
        var midi = new SequencerTrack();
        var audio = new SequencerTrack { Kind = TrackKind.Audio };
        Assert.Contains(Vm.Automation.ParametersFor(midi), p => p.Id == MidiControllerLanes.Sustain);
        Assert.DoesNotContain(Vm.Automation.ParametersFor(audio), p => p.Id == MidiControllerLanes.PitchBend);
        Assert.Equal("ピッチベンド", Vm.Automation.InfoFor(midi, MidiControllerLanes.PitchBend).DisplayName);
    }

    // ───── 録音でトラックに加える（SequencerViewModel） ─────

    [Fact]
    public void 録音_ペダルとピッチベンドをレーンに加え_ノートと合わせて1つの操作で戻せる()
    {
        Vm.CountInEnabled = false;
        Vm.Automation.IsPanelVisible = false;
        Vm.ToggleRecord();
        ReadTicks(100);
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.NoteOn, 0, 60, 100, 0, 0));
        Vm.OnMidiMessage(Cc(64, 127));
        ReadTicks(200);
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.NoteOn, 0, 60, 0, 0, 0));
        Vm.OnMidiMessage(Bend(4096));
        ReadTicks(100);
        Vm.OnMidiMessage(Cc(64, 0));
        Vm.OnMidiMessage(Cc(11, 100)); // 記録しない番号
        Vm.StopTransport();

        SequencerTrack track = Vm.Document.SelectedNoteTrack!;
        Assert.Single(track.Notes);
        AutomationLane sustain = track.Automation.Single(l => l.ParameterId == MidiControllerLanes.Sustain);
        Assert.Equal(new long[] { 100, 100, 400, 400 }, sustain.Points.Select(p => p.Tick));
        Assert.Contains(track.Automation, l => l.ParameterId == MidiControllerLanes.PitchBend);
        Assert.True(Vm.Automation.IsPanelVisible);
        Assert.Equal("録音", Vm.Document.History.UndoName);
        Assert.Contains("ペダル・ピッチベンドなどの動きも記録", _env.Status.Messages[^1]);

        Assert.True(Vm.Document.History.Undo());
        Assert.Empty(track.Notes);
        Assert.Empty(track.Automation);
    }

    [Fact]
    public void 録音_あるレーンは録った範囲だけ置き換える_ペダルだけでも加える()
    {
        SequencerTrack track = Vm.Document.SelectedNoteTrack!;
        var lane = new AutomationLane(MidiControllerLanes.Sustain) { Points = { P(0, 1), P(5000, 0) } };
        track.Automation.Add(lane);
        Vm.CountInEnabled = false;
        Vm.Seek(1000);
        Vm.ToggleRecord();
        ReadTicks(100);
        Vm.OnMidiMessage(Cc(64, 127));
        ReadTicks(100);
        Vm.StopTransport();

        Assert.Empty(track.Notes);
        Assert.Equal(new long[] { 0, 1100, 1100, 1200, 1200, 5000 }, lane.Points.Select(p => p.Tick));
        Assert.Contains("0 個のノートを録音しました（", _env.Status.Messages[^1]);
        Vm.Document.History.Undo();
        Assert.Equal(new[] { P(0, 1), P(5000, 0) }, lane.Points);
    }

    [Fact]
    public void 録音_何もしなければ何も加えない()
    {
        Vm.CountInEnabled = false;
        Vm.ToggleRecord();
        ReadTicks(100);
        Vm.StopTransport();
        Assert.Empty(Vm.Document.SelectedNoteTrack!.Automation);
        Assert.False(Vm.Document.History.CanUndo);
    }

    // ───── MIDI ファイル ─────

    private static MemoryStream Write(MidiEventCollection c)
    {
        c.PrepareForExport();
        var ms = new MemoryStream();
        MidiFile.Export(ms, c);
        return new MemoryStream(ms.ToArray());
    }

    [Fact]
    public void MIDIファイル_ペダルとピッチベンドとモジュレーションを書いて読み戻せる()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        SequencerTrack t = p.Tracks[0];
        t.Notes.Add(new NoteEvent(0, 1920, 60, 100));
        t.Automation.Add(new AutomationLane(MidiControllerLanes.Sustain) { Points = { P(0, 0), P(480, 0), P(480, 1), P(960, 1), P(960, 0) } });
        t.Automation.Add(new AutomationLane(MidiControllerLanes.PitchBend) { Points = { P(0, 0.5), P(120, 1), P(240, 0.5) } });
        t.Automation.Add(new AutomationLane(MidiControllerLanes.Modulation) { Points = { P(0, 0.3) } });
        t.Automation.Add(new AutomationLane(AutomationParameters.Volume) { Points = { P(0, 0.3) } }); // MIDI には書かない

        var ms = new MemoryStream();
        MidiFileConverter.Export(p, ms);
        MidiImportResult r = MidiFileConverter.Import(new MemoryStream(ms.ToArray()));
        SequencerTrack back = r.Project.Tracks[0];

        Assert.Empty(r.DroppedKinds);
        Assert.Equal(3, back.Automation.Count);
        AutomationLane sustain = back.Automation.Single(l => l.ParameterId == MidiControllerLanes.Sustain);
        Assert.Equal(new[] { P(0, 0), P(480, 0), P(480, 1), P(960, 1), P(960, 0) }, sustain.Points);
        AutomationLane bend = back.Automation.Single(l => l.ParameterId == MidiControllerLanes.PitchBend);
        Assert.Equal(1, AutomationCurve.ValueAt(bend.Points, 120)!.Value, 2);
        Assert.Equal(0.75, AutomationCurve.ValueAt(bend.Points, 60)!.Value, 1); // 途中も 30 tick おきに書く
        Assert.Equal(0.5, AutomationCurve.ValueAt(bend.Points, 300)!.Value, 2);
        AutomationLane mod = back.Automation.Single(l => l.ParameterId == MidiControllerLanes.Modulation);
        Assert.Equal(0.3, mod.Points[^1].Value, 1);
    }

    [Fact]
    public void MIDIファイル_書き出す値の並び_ペダルは段差だけ_同じ値は書かない()
    {
        var sustain = new AutomationLane(MidiControllerLanes.Sustain) { Points = { P(0, 0), P(100, 0), P(100, 1), P(200, 1) } };
        Assert.Equal(new[] { (0L, 0.0), (100L, 1.0) }, MidiFileConverter.ControllerSamples(sustain).ToArray());

        var mod = new AutomationLane(MidiControllerLanes.Modulation) { Points = { P(0, 0), P(90, 0.9), P(90, 0.9), P(200, 0.9) } };
        long[] ticks = MidiFileConverter.ControllerSamples(mod).Select(s => s.Tick).ToArray();
        Assert.Equal(new long[] { 0, 30, 60, 90 }, ticks);

        Assert.Empty(MidiFileConverter.ControllerSamples(new AutomationLane(MidiControllerLanes.PitchBend)));
    }

    [Fact]
    public void MIDIファイル_読み込まなかった情報の種類を知らせる_音のないチャンネルのペダルは捨てる()
    {
        var c = new MidiEventCollection(1, 480);
        c.AddTrack();
        var on = new NoteOnEvent(0, 1, 60, 100, 480);
        c.AddEvent(on, 0);
        c.AddEvent(on.OffEvent!, 0);
        c.AddEvent(new PatchChangeEvent(0, 1, 5), 0);
        c.AddEvent(new ControlChangeEvent(0, 1, MidiController.Expression, 100), 0);
        c.AddEvent(new ControlChangeEvent(0, 1, (MidiController)91, 40), 0);
        c.AddEvent(new ControlChangeEvent(0, 1, MidiController.MainVolume, 100), 0);
        c.AddEvent(new ControlChangeEvent(0, 1, MidiController.Pan, 64), 0);
        c.AddEvent(new ChannelAfterTouchEvent(10, 1, 50), 0);
        c.AddEvent(new NAudio.Midi.NoteEvent(20, 1, MidiCommandCode.KeyAfterTouch, 60, 30), 0);
        c.AddEvent(new SysexEvent(), 0);
        c.AddEvent(new ControlChangeEvent(0, 2, MidiController.Sustain, 127), 0); // 音のないチャンネル
        c.AddEvent(new PitchWheelChangeEvent(30, 2, 10000), 0);
        c.AddEvent(new MetaEvent(MetaEventType.EndTrack, 0, 960), 0);

        MidiImportResult r = MidiFileConverter.Import(Write(c));

        Assert.Equal(
            new[] { "そのほかのコントロールチェンジ（CC 11, 91）", MidiFileConverter.DroppedAftertouch, MidiFileConverter.DroppedProgramChange, MidiFileConverter.DroppedSysex }.OrderBy(x => x, StringComparer.Ordinal),
            r.DroppedKinds);
        Assert.Empty(Assert.Single(r.Project.Tracks).Automation);
    }

    [Fact]
    public void MIDIファイル_画面から読み込むと知らせてオートメーションの欄を開く()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        p.Tracks[0].Automation.Add(new AutomationLane(MidiControllerLanes.Sustain) { Points = { P(0, 0), P(0, 1) } });
        string path = _dir.File("pedal.mid");
        using (FileStream f = File.Create(path))
        {
            MidiFileConverter.Export(p, f);
        }

        Vm.Automation.IsPanelVisible = false;
        _env.Dialogs.ConfirmResults.Enqueue(true);
        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        Assert.True(Vm.ImportMidi());
        Assert.True(Vm.Automation.IsPanelVisible);
        Assert.DoesNotContain("読み込まなかった", _env.Status.Messages[^1]);
    }

    [Fact]
    public void MIDIファイル_画面から読み込むと捨てた種類をステータスバーに出す()
    {
        var c = new MidiEventCollection(1, 480);
        c.AddTrack();
        var on = new NoteOnEvent(0, 1, 60, 100, 480);
        c.AddEvent(on, 0);
        c.AddEvent(on.OffEvent!, 0);
        c.AddEvent(new PatchChangeEvent(0, 1, 5), 0);
        c.AddEvent(new MetaEvent(MetaEventType.EndTrack, 0, 960), 0);
        string path = _dir.File("patch.mid");
        File.WriteAllBytes(path, Write(c).ToArray());

        Vm.Automation.IsPanelVisible = false;
        _env.Dialogs.ConfirmResults.Enqueue(true);
        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        Assert.True(Vm.ImportMidi());
        Assert.Contains("読み込まなかった情報：音色の切り替え（プログラムチェンジ）", _env.Status.Messages[^1]);
        Assert.False(Vm.Automation.IsPanelVisible);
    }
}
