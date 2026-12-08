using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>オートメーションの再生・WAV 書き出し・保存のテスト。テンポ120では 1ティック＝50サンプル。複合条件は A-MCC-7～8。</summary>
public class AutomationPlaybackTests
{
    private static AutomationPoint P(long tick, double value) => new(tick, value);

    private static (SequencePlayer Player, FakeSynth Synth, SequencerProject Project) Create(Action<SequencerTrack> setup)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 1f;
        p.Tracks[0].Pan = 0.5f;
        setup(p.Tracks[0]);
        var synth = new FakeSynth { Level = 1f };
        synth.NoteOn(60, 1);
        var player = new SequencePlayer(new TransportClock()) { StopAtEnd = false };
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
        return (player, synth, p);
    }

    private static float[] Read(SequencePlayer player, int frames)
    {
        var buf = new float[frames * 2];
        player.Read(buf);
        return buf;
    }

    // ───── 再生用データ ─────

    // MCC：点がない || (記録中の判定がある && 記録中) → 使わない（A-MCC-7）
    [Theory]
    [InlineData(0, false, false, false)] // 点なし → 使わない
    [InlineData(1, false, false, true)] // 点あり・判定なし → 使う
    [InlineData(1, true, false, true)] // 点あり・判定あり・記録中でない → 使う
    [InlineData(1, true, true, false)] // 点あり・判定あり・記録中 → 使わない
    public void 再生用データ_使うレーン(int points, bool hasJudge, bool touched, bool used)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        var lane = new AutomationLane(AutomationParameters.Volume);
        if (points > 0)
        {
            lane.Points.Add(P(0, 0.3));
        }

        p.Tracks[0].Automation.Add(lane);
        Func<SequencerTrack, string, bool>? judge = hasJudge ? (_, _) => touched : null;
        PlaybackSnapshot s = PlaybackSnapshot.Build(p, new ISynthesizer[] { new FakeSynth() }, isTouched: judge);
        Assert.Equal(used, s.Tracks[0].VolumeLane is not null);
        Assert.Equal(used, s.HasAutomation);
    }

    [Fact]
    public void 再生用データ_音量_パン_そのほかに分ける()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Automation.Add(new AutomationLane(AutomationParameters.Pan) { Points = { P(0, 0.1) } });
        p.Tracks[0].Automation.Add(new AutomationLane("insert.0.mix") { Points = { P(0, 0.4) } });
        PlaybackSnapshot s = PlaybackSnapshot.Build(p, new ISynthesizer[] { new FakeSynth() });
        PlaybackTrack t = s.Tracks[0];
        Assert.Null(t.VolumeLane);
        Assert.Equal(new[] { P(0, 0.1) }, t.PanLane);
        PlaybackLane other = Assert.Single(t.OtherLanes);
        Assert.Equal("insert.0.mix", other.ParameterId);
        Assert.True(t.HasAutomation);
        Assert.False(PlaybackSnapshot.Empty.HasAutomation);

        // 写しなので、後からレーンを変えても再生用データは変わらない
        p.Tracks[0].Automation[0].Points[0] = P(0, 0.9);
        Assert.Equal(P(0, 0.1), t.PanLane![0]);
    }

    // ───── 計算 ─────

    // MCC：オートメーションを使う && レーンがある（A-MCC-8）
    [Theory]
    [InlineData(true, true, 0.25f)]
    [InlineData(true, false, 0.8f)]
    [InlineData(false, true, 0.8f)]
    [InlineData(false, false, 0.8f)]
    public void レーンの値かつまみの値か(bool automate, bool hasLane, float expected)
    {
        AutomationPoint[]? lane = hasLane ? new[] { P(0, 0.25) } : null;
        Assert.Equal(expected, SequencePlayer.LaneValue(lane, 100, automate, 0.8f), 5);
    }

    [Theory]
    [InlineData(1f, 0.5f, 1f, 1f)]
    [InlineData(1f, 0f, 1f, 0f)]
    [InlineData(1f, 1f, 0f, 1f)]
    [InlineData(0.5f, 0.25f, 0.5f, 0.25f)]
    public void 左右の音量(float volume, float pan, float left, float right)
    {
        (float l, float r) = SequencePlayer.Gains(volume, pan);
        Assert.Equal(left, l, 5);
        Assert.Equal(right, r, 5);
    }

    // ───── 再生 ─────

    [Fact]
    public void 再生_音量のオートメーションで大きさが変わる_止まっているときはつまみの値()
    {
        // 0ティックで0、100ティック（5000サンプル）で1
        var (player, _, _) = Create(t => t.Automation.Add(new AutomationLane(AutomationParameters.Volume) { Points = { P(0, 0), P(100, 1) } }));

        // 止まっているときはつまみ（1.0）
        Assert.Equal(1f, Read(player, 4)[0], 5);

        player.Start(0);
        float[] first = Read(player, 128);
        Assert.Equal(0f, first[0], 5);
        Assert.True(first[254] > 0f && first[254] < 0.03f);

        Read(player, 5000);
        float[] later = Read(player, 4);
        Assert.Equal(1f, later[0], 3);
        Assert.Equal(1f, later[1], 3);
    }

    [Fact]
    public void 再生_パンのオートメーション()
    {
        var (player, _, _) = Create(t => t.Automation.Add(new AutomationLane(AutomationParameters.Pan) { Points = { P(0, 0) } }));
        player.Start(0);
        float[] buf = Read(player, 4);
        Assert.Equal(1f, buf[0], 5);
        Assert.Equal(0f, buf[1], 5);
    }

    [Fact]
    public void 再生_値は区切りごとに計算し直す()
    {
        var (player, _, _) = Create(t => t.Automation.Add(new AutomationLane(AutomationParameters.Volume) { Points = { P(0, 0), P(100, 1) } }));
        player.Start(0);

        // 1回で長く読んでも、128 フレームごとに値が進む（直線で増える）
        float[] buf = Read(player, 1024);
        Assert.True(buf[2 * 1000] > buf[2 * 500]);
        Assert.Equal(1000 / 5000f, buf[2 * 1000], 2);
    }

    [Fact]
    public void 再生_そのほかのパラメーターは渡す先へ_なければ何もしない()
    {
        var (player, _, _) = Create(t => t.Automation.Add(new AutomationLane("insert.1.mix") { Points = { P(0, 0.4) } }));
        player.Start(0);
        Read(player, 4); // 渡す先なし

        var received = new List<(int, string, double)>();
        player.ParameterSink = (track, id, value) => received.Add((track, id, value));
        Read(player, 4);
        Assert.Equal((0, "insert.1.mix", 0.4), Assert.Single(received));

        // 止めると渡さない
        received.Clear();
        player.Stop();
        Read(player, 4);
        Assert.Empty(received);
    }

    [Fact]
    public void WAV書き出し_オートメーションを反映する()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 127));
        p.Tracks[0].Volume = 1f;
        var silent = p.Tracks[0].Automation;
        silent.Add(new AutomationLane(AutomationParameters.Volume) { Points = { P(0, 0) } });

        var withLane = new MemoryStream();
        WavExporter.Export(p, new FakeSynthFactory(), withLane, 16, null, CancellationToken.None);
        silent.Clear();
        var without = new MemoryStream();
        WavExporter.Export(p, new FakeSynthFactory(), without, 16, null, CancellationToken.None);

        Assert.Equal(without.Length, withLane.Length);
        Assert.All(withLane.ToArray().Skip(44), b => Assert.Equal(0, b));
        Assert.Contains(without.ToArray().Skip(44), b => b != 0);
    }

    // ───── 保存 ─────

    [Fact]
    public void 保存_オートメーションも保存して読み込める()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Automation.Add(new AutomationLane(AutomationParameters.Volume) { IsVisible = false, Points = { P(0, 0.1), P(480, 0.9) } });
        SequencerProject loaded = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p));
        AutomationLane lane = Assert.Single(loaded.Tracks[0].Automation);
        Assert.Equal("track.volume", lane.ParameterId);
        Assert.False(lane.IsVisible);
        Assert.Equal(new[] { P(0, 0.1), P(480, 0.9) }, lane.Points);
    }

    [Fact]
    public void 読み込み_オートメーションがない古いファイル_おかしな値を直す()
    {
        string old = """{ "version": 1, "tempo": 120, "tracks": [ { "name": "a", "notes": [] } ] }""";
        Assert.Empty(ProjectSerializer.Deserialize(old).Tracks[0].Automation);

        string json = """
        { "version": 1, "tracks": [ { "name": "a", "automation": [
            null,
            { "parameterId": "", "points": [] },
            { "parameterId": "track.pan", "points": null },
            { "parameterId": "track.volume", "points": [ { "tick": 300, "value": 5 }, { "tick": -1, "value": -2 } ] },
            { "parameterId": "track.volume", "points": [] }
        ] }, { "name": "b", "automation": null } ] }
        """;
        SequencerProject p = ProjectSerializer.Deserialize(json);
        Assert.Equal(new[] { "track.pan", "track.volume" }, p.Tracks[0].Automation.Select(l => l.ParameterId));
        Assert.Empty(p.Tracks[0].Automation[0].Points);
        Assert.Equal(new[] { P(0, 0), P(300, 1) }, p.Tracks[0].Automation[1].Points);
        Assert.Empty(p.Tracks[1].Automation);
    }
}

/// <summary>シーケンサー画面とオートメーションのつながりのテスト。</summary>
public sealed class AutomationIntegrationTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    [Fact]
    public void 再生中につまみを動かすと記録し_止めるとレーンになる()
    {
        Vm.Automation.IsWriteEnabled = true;
        Vm.TogglePlay();
        Assert.True(Vm.Player.IsPlaying);
        Vm.Tracks[0].Volume = 0.3;
        Vm.Tracks[0].Pan = 0.1;
        Vm.Tracks[0].Mute = true; // 音量・パン以外は記録しない
        Assert.True(Vm.Automation.IsTouched(Vm.Tracks[0].Model, AutomationParameters.Volume));
        Vm.StopTransport();
        Assert.Equal(2, Vm.Tracks[0].Model.Automation.Count);
        Assert.Contains("2 本のオートメーションを記録しました。", _env.Status.Messages);
        Assert.Equal(2, Vm.Automation.Lanes.Count);
    }

    [Fact]
    public void 記録OFFや停止中は記録しない_最後まで再生して止まったときも確定する()
    {
        Vm.Tracks[0].Volume = 0.3;
        Vm.StopTransport();
        Assert.Empty(Vm.Tracks[0].Model.Automation);

        Vm.Automation.IsWriteEnabled = true;
        Vm.TogglePlay();
        Vm.Tracks[0].Volume = 0.5;
        Vm.Player.Stop(); // 自動で止まった場合と同じ
        Vm.RefreshPosition();
        Assert.Single(Vm.Tracks[0].Model.Automation);
        Assert.False(Vm.Automation.Recorder.IsRecording);
    }

    [Fact]
    public void レーンは再生用データに入る_記録中は外す()
    {
        Vm.Automation.SelectedAddParameter = AutomationParameters.PanInfo;
        Vm.Automation.AddLane();
        AutomationLaneItem item = Vm.Automation.Lanes[0];
        Vm.Automation.MouseDown(item, 0, 0.2, 1, 0.01);
        Vm.Automation.MouseUp();
        Assert.NotNull(Vm.Player.Snapshot.Tracks[0].PanLane);

        Vm.Automation.IsWriteEnabled = true;
        Vm.TogglePlay();
        Vm.Tracks[0].Pan = 0.9;
        Assert.Null(Vm.Player.Snapshot.Tracks[0].PanLane);
        Vm.StopTransport();
        Assert.NotNull(Vm.Player.Snapshot.Tracks[0].PanLane);
    }

    [Fact]
    public void 記録中にトラックを消したら何も書き込まない()
    {
        Vm.AddTrack();
        Vm.Automation.IsWriteEnabled = true;
        Vm.TogglePlay();
        Vm.Tracks[1].Volume = 0.2;
        Assert.True(Vm.RemoveTrack());
        Vm.StopTransport();
        Assert.DoesNotContain(_env.Status.Messages, m => m.Contains("オートメーション"));
        Assert.Empty(Vm.Tracks[0].Model.Automation);
    }
}
