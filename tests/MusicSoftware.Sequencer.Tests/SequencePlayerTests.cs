using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>SequencePlayer（再生エンジン）のテスト。テンポ120では 1ティック＝50サンプル。</summary>
public class SequencePlayerTests
{
    private static (SequencePlayer Player, FakeSynth Synth, SequencerProject Project) Create(params NoteEvent[] notes)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.AddRange(notes);
        p.Tracks[0].Volume = 1f;
        var synth = new FakeSynth();
        var clock = new TransportClock();
        var player = new SequencePlayer(clock);
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
        return (player, synth, p);
    }

    private static float[] Read(SequencePlayer player, int frames)
    {
        var buf = new float[frames * 2];
        Assert.Equal(buf.Length, player.Read(buf));
        return buf;
    }

    [Fact]
    public void 作成_時計がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SequencePlayer(null!));
        var player = new SequencePlayer(new TransportClock());
        Assert.Equal(48000, player.WaveFormat.SampleRate);
        Assert.Equal(2, player.WaveFormat.Channels);
        Assert.Throws<ArgumentNullException>(() => player.SetSnapshot(null!));
    }

    [Fact]
    public void 停止中_楽器の音は出す_位置は進まない()
    {
        var (player, synth, _) = Create();
        synth.NoteOn(60, 1);
        float[] buf = Read(player, 100);
        Assert.Equal(0.1f, buf[0], 5);
        Assert.Equal(0, player.PositionTick);
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public void 再生_ノートの開始と終了をサンプル単位で送る()
    {
        var (player, synth, _) = Create(new NoteEvent(480, 480, 60, 127));
        player.Start(0);
        Assert.True(player.IsPlaying);
        Read(player, 24000);
        Assert.DoesNotContain("on 60 1.00", synth.Log);
        Read(player, 1);
        Assert.Contains("on 60 1.00", synth.Log);
        Read(player, 24000);
        Assert.Contains("off 60", synth.Log);
        Assert.Equal(960, player.PositionTick);
    }

    [Fact]
    public void 再生_鳴らさないトラックはノートオンを送らない()
    {
        var (player, synth, p) = Create(new NoteEvent(0, 10, 60, 100));
        p.Tracks[0].Mute = true;
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
        player.Start(0);
        Read(player, 1000);
        Assert.DoesNotContain(synth.Log, l => l.StartsWith("on", StringComparison.Ordinal));
        Assert.Contains("off 60", synth.Log);
    }

    [Fact]
    public void 再生_最後のノートを過ぎたら自動で止まる()
    {
        var (player, _, _) = Create(new NoteEvent(0, 480, 60, 100));
        player.Start(0);
        Read(player, (int)((480 + SequencePlayer.EndMarginTicks) * 50) + 10);
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public void 再生_自動停止しない設定なら続ける()
    {
        var (player, _, _) = Create(new NoteEvent(0, 480, 60, 100));
        player.StopAtEnd = false;
        player.Start(0);
        Read(player, 100_000);
        Assert.True(player.IsPlaying);
    }

    [Fact]
    public void ループ_終わりで音を止めて始めに戻る()
    {
        var (player, synth, p) = Create(new NoteEvent(0, 960, 60, 100));
        p.Loop = new LoopRange { Enabled = true, StartTick = 0, EndTick = 480 };
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
        player.Start(0);
        Read(player, 24000 + 10);
        Assert.Equal(2, synth.Log.Count(l => l == "on 60 0.79"));
        Assert.Contains("alloff", synth.Log);
        Assert.True(player.PositionTick < 480);
        Assert.True(player.IsPlaying);
    }

    [Fact]
    public void ループ_範囲より後から再生するとすぐ始めに戻る()
    {
        var (player, synth, p) = Create(new NoteEvent(100, 10, 60, 100));
        p.Loop = new LoopRange { Enabled = true, StartTick = 100, EndTick = 200 };
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
        player.Start(5000);
        Read(player, 1);
        Assert.Contains(synth.Log, l => l.StartsWith("on 60", StringComparison.Ordinal));
    }

    [Fact]
    public void 停止_すべての音を止める()
    {
        var (player, synth, _) = Create(new NoteEvent(0, 4800, 60, 100));
        player.Start(0);
        Read(player, 10);
        player.Stop();
        Assert.False(player.IsPlaying);
        Assert.Equal("alloff", synth.Log[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 移動_再生中なら音を止める(bool playing)
    {
        var (player, synth, _) = Create(new NoteEvent(0, 4800, 60, 100));
        if (playing)
        {
            player.Start(0);
            Read(player, 10);
        }

        synth.Log.Clear();
        player.Seek(-50);
        Assert.Equal(0, player.PositionTick);
        player.Seek(1000);
        Assert.Equal(1000, player.PositionTick);
        Assert.Equal(playing, synth.Log.Contains("alloff"));
    }

    [Fact]
    public void データの差し替え_外れた楽器と鳴らなくなった楽器だけ止める()
    {
        var a = new FakeSynth();
        var b = new FakeSynth();
        var c = new FakeSynth();
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks.Add(new SequencerTrack());
        p.Tracks.Add(new SequencerTrack());
        var player = new SequencePlayer(new TransportClock());
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { a, b, c }));

        // a はそのまま、b はミュートに、c は外れる
        p.Tracks.RemoveAt(2);
        p.Tracks[1].Mute = true;
        PlaybackSnapshot next = PlaybackSnapshot.Build(p, new ISynthesizer[] { a, b });
        player.SetSnapshot(next);
        Assert.Same(next, player.Snapshot);
        Assert.DoesNotContain("alloff", a.Log);
        Assert.Contains("alloff", b.Log);
        Assert.Contains("alloff", c.Log);

        // 鳴らないまま差し替えても止めない（前から鳴らない）
        b.Log.Clear();
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { a, b }));
        Assert.DoesNotContain("alloff", b.Log);
    }

    [Fact]
    public void 音量とパン_左右の大きさ()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 0.5f;
        p.Tracks[0].Pan = 0.25f;
        var synth = new FakeSynth();
        synth.NoteOn(60, 1);
        var player = new SequencePlayer(new TransportClock());
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
        float[] buf = Read(player, 2);
        Assert.Equal(0.1f * 0.5f, buf[0], 5);
        Assert.Equal(0.1f * 0.5f * 0.5f, buf[1], 5);
    }

    [Fact]
    public void 大きなバッファと奇数の長さ()
    {
        var (player, synth, _) = Create();
        synth.NoteOn(60, 1);
        var big = new float[10001];
        player.Read(big);
        Assert.Equal(0.1f, big[9999], 5);
        Assert.Equal(0, big[10000]);
    }

    [Fact]
    public void メトロノーム_ONなら拍で鳴る_OFFなら鳴らない()
    {
        var (player, _, _) = Create();
        player.StopAtEnd = false;
        player.MetronomeVolume = 2;
        Assert.Equal(1, player.MetronomeVolume);
        player.MetronomeEnabled = true;
        player.Start(0);
        Assert.Contains(Read(player, 1000), v => v != 0);

        var (quiet, _, _) = Create();
        quiet.StopAtEnd = false;
        quiet.Start(0);
        Assert.All(Read(quiet, 1000), v => Assert.Equal(0, v));
    }

    [Fact]
    public void カウントイン_メトロノームOFFでも手前の1小節は鳴る()
    {
        var (player, _, _) = Create();
        player.StopAtEnd = false;
        player.Start(0, 1920);
        Assert.Equal(-1920, player.PositionTick);
        Assert.Contains(Read(player, 1000), v => v != 0);

        // カウントインの後（位置 0 以降）は鳴らない
        Read(player, (1920 * 50) - 1000 + 3000);
        Assert.All(Read(player, 1000), v => Assert.Equal(0, v));
        Assert.True(player.PositionTick > 0);
    }

    [Fact]
    public void テンポ変更_次の読み出しから反映()
    {
        var clock = new TransportClock { Tempo = 120 };
        var player = new SequencePlayer(clock) { StopAtEnd = false };
        player.Start(0);
        player.Read(new float[2000]);
        Assert.Equal(20, player.PositionTick);
        clock.Tempo = 240;
        player.Read(new float[2000]);
        Assert.Equal(60, player.PositionTick);
    }

    [Fact]
    public void カウントイン中は自動停止しない_終わってから余白を過ぎたら止まる()
    {
        var (player, _, _) = Create();
        player.Start(0, 1920);
        Read(player, 1920 * 50);
        Assert.True(player.IsPlaying);
        Read(player, (int)(SequencePlayer.EndMarginTicks * 50) + 10);
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public void データの差し替え_鳴らなかった楽器が鳴るようになっても止めない()
    {
        var a = new FakeSynth();
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Mute = true;
        var player = new SequencePlayer(new TransportClock());
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { a }));
        p.Tracks[0].Mute = false;
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { a }));
        Assert.DoesNotContain("alloff", a.Log);
    }
}
