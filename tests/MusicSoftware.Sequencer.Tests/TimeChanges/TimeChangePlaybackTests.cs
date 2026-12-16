using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests.TimeChanges;

/// <summary>テンポ・拍子の変化点のある曲の時計・再生・メトロノーム・音声クリップ・書き出しの範囲のテスト（Issue #164、U-TC-20〜）。</summary>
public sealed class TimeChangePlaybackTests
{
    private const int Rate = 48000;

    // 120 BPM（1 秒＝960 ティック）→ 960 ティック（1 秒）から 240 BPM（1 秒＝1920 ティック）
    private static SequencerProject TempoUp()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.TempoChanges.Add(new TempoChange(960, 240));
        return p;
    }

    private static (SequencePlayer Player, TransportClock Clock) Player(SequencerProject p, Func<string, AudioClipData?>? clips = null)
    {
        var clock = new TransportClock(Rate);
        clock.Apply(p);
        var player = new SequencePlayer(clock) { StopAtEnd = false };
        player.SetSnapshot(PlaybackSnapshot.Build(p, p.Tracks.Select(_ => (ISynthesizer)new SilentSynthesizer()).ToList(), clipData: clips));
        return (player, clock);
    }

    [Fact]
    public void U_TC_20_時計は変化点を取り込み_位置ごとの進み方とサンプル数を返す()
    {
        var clock = new TransportClock(Rate);
        Assert.Throws<ArgumentNullException>(() => clock.Apply(null!));
        SequencerProject p = TempoUp();
        p.Numerator = 3;
        p.MeterChanges.Add(new MeterChange(2, 4, 4));
        clock.Apply(p);
        Assert.Equal(120, clock.Tempo);
        Assert.Equal(3, clock.Numerator);
        Assert.Equal(4, clock.Denominator);
        Assert.Equal(1440, clock.TicksPerBar);
        Assert.Equal(480, clock.TicksPerBeat);
        Assert.Equal(960.0 / Rate, clock.TicksPerSample, 12);
        Assert.Equal(1920.0 / Rate, clock.TicksPerSampleAt(1000), 12);
        Assert.Equal(Rate, clock.TicksToSamples(960)); // 1 秒
        Assert.Equal(Rate * 3 / 2, clock.TicksToSamples(1920)); // 1 秒 + 0.5 秒
        Assert.Equal(1920, clock.SamplesToTicks(Rate * 3 / 2), 9);
        Assert.Equal("3:1:000", clock.FormatPosition(2880));
        Assert.True(clock.TempoMap.HasChanges);
        Assert.True(clock.Timeline.HasChanges);

        // 最初の値を直接変えると、途中の変化点はなくなる
        clock.Tempo = 60;
        clock.Numerator = 2;
        clock.Denominator = 8;
        Assert.False(clock.TempoMap.HasChanges);
        Assert.False(clock.Timeline.HasChanges);
        Assert.Equal(480, clock.TicksPerBar);
    }

    [Fact]
    public void U_TC_21_再生はテンポの変化点で速さが変わる()
    {
        (SequencePlayer player, _) = Player(TempoUp());
        player.Start(0);
        player.Read(new float[Rate * 3]); // 1 秒で 960、残り 0.5 秒で 960
        Assert.Equal(1920, player.PositionTick);
    }

    [Fact]
    public void U_TC_22_音声クリップはテンポが変わっても頭からの秒数で読む()
    {
        // 値がフレーム番号÷48000 になる波形（読んだ位置が秒で分かる）
        var stereo = new float[Rate * 2 * 2];
        for (int i = 0; i < Rate * 2; i++)
        {
            stereo[i * 2] = stereo[(i * 2) + 1] = (float)i / Rate;
        }

        var data = new AudioClipData(stereo, Rate);
        SequencerProject p = TempoUp();
        var audio = new SequencerTrack { Name = "音声", Kind = TrackKind.Audio, Volume = 1f, Pan = 0.5f };
        audio.Clips.Add(new AudioClipRegion("a.wav", 0, 2));
        p.Tracks.Add(audio);
        (SequencePlayer player, _) = Player(p, _ => data);
        player.Start(0);
        var buf = new float[(Rate * 5 / 4) * 2];
        player.Read(buf);
        Assert.Equal(1.25f, buf[^2], 2);
        Assert.Equal(960 + 480, player.PositionTick); // 1.25 秒 = 1 秒（960）+ 0.25 秒（480）
    }

    [Fact]
    public void U_TC_23_メトロノームは拍子の変化点から新しい拍子で小節の頭を鳴らす()
    {
        // 2/4（960）を 1 小節 → 2 小節目から 3/4。テンポ 120 では 1 拍＝0.5 秒＝24000 フレーム
        SequencerProject p = SequencerProject.CreateDefault();
        p.Numerator = 2;
        p.MeterChanges.Add(new MeterChange(1, 3, 4));
        (SequencePlayer player, _) = Player(p);
        player.MetronomeEnabled = true;
        player.Start(0);
        var buf = new float[Rate * 3 * 2]; // 6 拍分
        player.Read(buf);
        double Peak(int beat) => Enumerable.Range(beat * 24000, 1000).Max(i => Math.Abs(buf[i * 2]));

        // 頭（小節の頭）が強く、拍は弱い：0=頭, 1=拍, 2=頭（3/4 の始め）, 3=拍, 4=拍, 5=頭
        Assert.True(Peak(0) > Peak(1) * 1.2);
        Assert.True(Peak(2) > Peak(1) * 1.2);
        Assert.True(Peak(3) < Peak(2) * 0.8);
        Assert.True(Peak(4) < Peak(2) * 0.8);
        Assert.True(Peak(5) > Peak(4) * 1.2);
    }

    [Fact]
    public void U_TC_24_音声クリップの終わりは変化点を含めて求める()
    {
        SequencerProject p = TempoUp();
        var clip = new AudioClipRegion("a.wav", 0, 1.5);
        Assert.Equal(1920, p.ClipEndTick(clip)); // 1 秒で 960、残り 0.5 秒で 960
        Assert.Equal(1920, p.SecondsToTicks(0, 1.5), 9);
        Assert.Equal(1.5, p.TicksToSeconds(0, 1920), 9);
        Assert.Equal(1.5 / 1920, p.SecondsPerTick(0, 1.5), 12); // 平均
        Assert.Equal(1.0 / 1920, p.SecondsPerTick(960, 0), 12); // 長さ 0 はその位置のテンポ
        Assert.Equal(1.0 / 960, p.SecondsPerTick(0, -1), 12);
        Assert.Throws<ArgumentNullException>(() => SequencerProject.ClipEndTick(null!, p.BuildTempoMap()));
        Assert.Throws<ArgumentNullException>(() => SequencerProject.ClipEndTick(clip, null!));

        var audio = new SequencerTrack { Kind = TrackKind.Audio };
        audio.Clips.Add(clip);
        p.Tracks.Add(audio);
        Assert.Equal(1920, p.EndTick);
    }

    [Fact]
    public void U_TC_25_書き出しの小節の範囲と曲の小節数は拍子の変化点を数える()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.MeterChanges.Add(new MeterChange(1, 3, 4)); // 1 小節目 1920、2 小節目から 1440
        Assert.Equal(new TickRange(1920, 1920 + 1440 + 1440), ExportRange.Bars(2, 3).Resolve(p));
        Assert.Equal(1, ExportRange.SongBars(p)); // 音なし
        p.Tracks[0].Notes.Add(new NoteEvent(1920 + 1440, 10, 60, 100));
        Assert.Equal(3, ExportRange.SongBars(p));

        // 区切りで切った音声クリップの長さは、変化点を含めた秒で求める
        SequencerProject t = TempoUp();
        var audio = new SequencerTrack { Kind = TrackKind.Audio };
        audio.Clips.Add(new AudioClipRegion("a.wav", 0, 3));
        t.Tracks.Add(audio);
        SequencerProject cut = ExportRange.Trim(t, new TickRange(0, 1920));
        Assert.Equal(1.5, cut.Tracks[1].Clips[0].DurationSeconds, 6);
    }

    [Fact]
    public void U_TC_26_書き出しの長さのサンプル数は変化点を含める()
    {
        SequencerProject p = TempoUp();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 1920, 60, 100));
        var clock = new TransportClock(Rate);
        clock.Apply(p);
        Assert.Equal(Rate * 3 / 2, clock.TicksToSamples(p.EndTick));
    }
}
