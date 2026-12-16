using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests.TempoSync;

/// <summary>
/// 音声クリップを曲のテンポに合わせる（Issue #166）のモデル・換算・伸び縮み・覚えておく部品・再生データのテスト（U-CT-01〜）。
/// 120 BPM・480 ティック/拍なので 1 秒＝960 ティック。
/// </summary>
public sealed class ClipTempoModelTests
{
    private const int Rate = 48000;

    private static AudioClipData Sine(double seconds, int rate = Rate, double hz = 440)
    {
        int frames = (int)Math.Round(seconds * rate);
        var stereo = new float[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            float v = (float)(0.5 * Math.Sin(2 * Math.PI * hz * f / rate));
            stereo[f * 2] = v;
            stereo[(f * 2) + 1] = v;
        }

        return new AudioClipData(stereo, rate);
    }

    private static AudioClipRegion Synced(double sourceTempo, long start = 0, double seconds = 1) =>
        new("a.wav", start, seconds) { SourceTempo = sourceTempo, FollowTempo = true };

    /// <summary>テストでは裏で作る処理をためておき、あとで動かす。</summary>
    private sealed class QueueRunner
    {
        public List<Action> Actions { get; } = new();

        public Task Run(Action action)
        {
            Actions.Add(action);
            return Task.CompletedTask;
        }

        public void RunAll()
        {
            List<Action> actions = Actions.ToList();
            Actions.Clear();
            foreach (Action action in actions)
            {
                action();
            }
        }
    }

    // ───────── モデル ─────────

    [Theory]
    [InlineData(false, null, false)]
    [InlineData(false, 120.0, false)]
    [InlineData(true, null, false)]
    [InlineData(true, 120.0, true)]
    public void U_CT_01_合わせるのはオンで元のテンポが分かるときだけ(bool follow, double? tempo, bool expected)
    {
        var clip = new AudioClipRegion("a.wav", 0, 1) { FollowTempo = follow, SourceTempo = tempo };
        Assert.Equal(expected, clip.IsTempoSynced);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(double.NaN, null)]
    [InlineData(double.PositiveInfinity, null)]
    [InlineData(0.0, null)]
    [InlineData(-5.0, null)]
    [InlineData(10.0, 20.0)]
    [InlineData(500.0, 300.0)]
    [InlineData(123.456, 123.46)]
    public void U_CT_02_元のテンポは範囲に収めて小数2桁(double? input, double? expected)
    {
        Assert.Equal(expected, AudioClipRegion.CleanTempo(input));
    }

    [Theory]
    [InlineData(double.NaN, true, null, false)]
    [InlineData(500.0, false, 300.0, false)]
    [InlineData(120.0, true, 120.0, true)]
    public void U_CT_03_読み込んだ値を直す_元のテンポがなければ合わせない(double tempo, bool follow, double? expectedTempo, bool expectedFollow)
    {
        var clip = new AudioClipRegion("a.wav", 0, 1) { SourceTempo = tempo, FollowTempo = follow };
        clip.Normalize();
        Assert.Equal(expectedTempo, clip.SourceTempo);
        Assert.Equal(expectedFollow, clip.FollowTempo);
    }

    [Fact]
    public void U_CT_04_複製と保存で元のテンポと合わせる設定を引き継ぐ()
    {
        AudioClipRegion clip = Synced(95.5);
        AudioClipRegion copy = clip.Clone();
        Assert.Equal((95.5, true), (copy.SourceTempo!.Value, copy.FollowTempo));

        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks.Add(new SequencerTrack { Name = "音声", Kind = TrackKind.Audio });
        p.Tracks[1].Clips.Add(clip);
        string json = ProjectSerializer.Serialize(p);
        Assert.Contains("\"version\": 3", json);
        AudioClipRegion loaded = ProjectSerializer.Deserialize(json).Tracks[1].Clips[0];
        Assert.Equal((95.5, true), (loaded.SourceTempo!.Value, loaded.FollowTempo));
        Assert.Equal(SequencerProject.CurrentVersion, ProjectSerializer.Deserialize(json).Version);
    }

    [Theory]
    [InlineData(false, false, SequencerProject.VersionWithoutTimeChanges)]
    [InlineData(true, false, SequencerProject.CurrentVersion)]
    [InlineData(false, true, SequencerProject.CurrentVersion)]
    [InlineData(true, true, SequencerProject.CurrentVersion)]
    public void U_CT_05_保存の版_変化点か合わせるクリップがあれば版3(bool timeChanges, bool synced, int expected)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks.Add(new SequencerTrack { Name = "音声", Kind = TrackKind.Audio });
        p.Tracks[1].Clips.Add(new AudioClipRegion("a.wav", 0, 1) { SourceTempo = 100, FollowTempo = synced });
        if (timeChanges)
        {
            p.TempoChanges.Add(new TempoChange(1920, 90));
        }

        Assert.Equal(synced, p.HasTempoSyncedClips);
        Assert.Equal(expected, p.RequiredVersion);
    }

    // ───────── 秒とティックの換算 ─────────

    [Fact]
    public void U_CT_06_合わせないクリップは曲のテンポ_合わせるクリップは元のテンポで換算()
    {
        var map = new TempoMap(120, new[] { new TempoChange(960, 60) });
        Assert.Throws<ArgumentNullException>(() => ClipClock.For(null!, map));
        Assert.Throws<ArgumentNullException>(() => ClipClock.For(Synced(120), null!));

        ClipClock plain = ClipClock.For(new AudioClipRegion("a.wav", 0, 2), map);
        Assert.False(plain.IsTempoSynced);
        Assert.Equal(960 + 480, plain.TickAfter(0, 2), 6);       // 1 秒で 960、次の 1 秒は 60 BPM で 480
        Assert.Equal(2, plain.SecondsBetween(0, 1440), 6);

        ClipClock synced = ClipClock.For(Synced(60), map);       // 元が 60 BPM：1 秒＝480 ティック（曲のテンポに関わらず）
        Assert.True(synced.IsTempoSynced);
        Assert.Equal(100 + 960, synced.TickAfter(100, 2), 6);
        Assert.Equal(2, synced.SecondsBetween(100, 1060), 6);
    }

    [Fact]
    public void U_CT_07_終わりの位置と波形の1ティックの秒()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tempo = 60;
        AudioClipRegion synced = Synced(120, 480, 2);            // 元 120 BPM の 2 秒＝4 拍＝1920 ティック
        var plain = new AudioClipRegion("a.wav", 480, 2);        // 曲 60 BPM の 2 秒＝2 拍＝960 ティック
        Assert.Equal(480 + 1920, p.ClipEndTick(synced));
        Assert.Equal(480 + 960, p.ClipEndTick(plain));
        Assert.Equal(60.0 / (120 * SequencerProject.Ppq), p.SecondsPerTick(synced, 480, 2), 12);
        Assert.Equal(p.SecondsPerTick(480, 2), p.SecondsPerTick(plain, 480, 2), 12);
        Assert.Throws<ArgumentNullException>(() => p.SecondsPerTick(null!, 0, 1));
    }

    [Fact]
    public void U_CT_08_書き出しの範囲で切るとき_合わせるクリップは元のテンポで秒に直す()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tempo = 60;
        p.Tracks.Add(new SequencerTrack { Name = "音声", Kind = TrackKind.Audio });
        p.Tracks[1].Clips.Add(Synced(120, 0, 4));                // 4 秒＝8 拍
        p.Tracks[1].Clips.Add(new AudioClipRegion("b.wav", 0, 4)); // 4 秒＝4 拍
        List<AudioClipRegion> cut = ExportRange.Trim(p, new TickRange(0, 960)).Tracks[1].Clips; // 2 拍まで
        Assert.Equal(1.0, cut[0].DurationSeconds, 9);            // 元 120 BPM の 2 拍＝1 秒
        Assert.Equal(2.0, cut[1].DurationSeconds, 9);            // 曲 60 BPM の 2 拍＝2 秒
    }

    // ───────── 伸び縮み ─────────

    [Fact]
    public void U_CT_09_伸び縮みの引数の確認()
    {
        AudioClipData data = Sine(0.1);
        var map = new TempoMap(120);
        Assert.Throws<ArgumentNullException>(() => ClipStretch.Render(null!, Synced(120), map));
        Assert.Throws<ArgumentNullException>(() => ClipStretch.Render(data, null!, map));
        Assert.Throws<ArgumentNullException>(() => ClipStretch.Render(data, Synced(120), null!));
        Assert.Throws<ArgumentException>(() => ClipStretch.Render(data, new AudioClipRegion("a.wav", 0, 0.1) { SourceTempo = 120 }, map));
    }

    [Fact]
    public void U_CT_10_曲と元のテンポが同じなら元の音をそのまま使う()
    {
        AudioClipData data = Sine(0.5);
        AudioClipRegion clip = Synced(120, 0, 0.5);
        clip.FadeInSeconds = 0.1;
        StretchedClip result = ClipStretch.Render(data, clip, new TempoMap(120));
        Assert.Same(data, result.Data);
        Assert.Equal(ClipEnvelope.From(clip), result.Envelope);
    }

    [Fact]
    public void U_CT_11_使う範囲がなければ伸び縮みしない_鍵は空()
    {
        AudioClipData data = Sine(0.5);
        AudioClipRegion clip = Synced(100, 0, 0.5);
        clip.OffsetSeconds = 1;                                  // ファイルより後ろ
        var map = new TempoMap(120);
        Assert.Equal(0, ClipStretch.UsedSeconds(data, clip));
        Assert.Null(ClipStretch.BuildMap(clip, map, Rate, 0));
        Assert.Equal(string.Empty, ClipStretch.KeyOf(data, clip, map));
        Assert.Same(data, ClipStretch.Render(data, clip, map).Data);
    }

    [Theory]
    [InlineData(0.5, 0.0, 0.5)]   // 長さ 0（分からない）はファイルの残り全部
    [InlineData(0.5, 0.2, 0.2)]   // 長さどおり
    [InlineData(0.5, 0.8, 0.5)]   // ファイルより長ければ残りまで
    public void U_CT_12_使う範囲の長さ(double file, double duration, double expected)
    {
        Assert.Equal(expected, ClipStretch.UsedSeconds(Sine(file), new AudioClipRegion("a.wav", 0, duration)), 9);
    }

    [Fact]
    public void U_CT_13_元の倍の速さの曲なら半分の長さになり_フェードも曲の時間に直す()
    {
        AudioClipData data = Sine(1);
        AudioClipRegion clip = Synced(60, 0, 1);                 // 元 60 BPM の 1 秒＝1 拍、曲 120 BPM では 0.5 秒
        clip.FadeInSeconds = 0.2;
        clip.FadeOutSeconds = 0.4;
        clip.GainDb = -6;
        StretchedClip result = ClipStretch.Render(data, clip, new TempoMap(120));
        Assert.Equal(0.5, result.Data.DurationSeconds, 3);
        Assert.Equal(0, result.Envelope.OffsetSeconds);
        Assert.Equal(0.5, result.Envelope.LengthSeconds, 3);
        Assert.Equal(0.1, result.Envelope.FadeInSeconds, 3);
        Assert.Equal(0.2, result.Envelope.FadeOutSeconds, 3);
        Assert.Equal(ClipEnvelope.From(clip).Gain, result.Envelope.Gain);
    }

    [Fact]
    public void U_CT_14_使い始めがあれば_その所から伸び縮みさせる()
    {
        AudioClipData data = Sine(1);
        AudioClipRegion clip = Synced(60, 0, 0.5);
        clip.OffsetSeconds = 0.25;
        StretchedClip result = ClipStretch.Render(data, clip, new TempoMap(120));
        Assert.Equal(0.25, result.Data.DurationSeconds, 3);
        Assert.NotEqual(ClipStretch.KeyOf(data, Synced(60, 0, 0.5), new TempoMap(120)), ClipStretch.KeyOf(data, clip, new TempoMap(120)));
    }

    [Fact]
    public void U_CT_15_クリップの中のテンポの変化点ごとに対応の点を置く()
    {
        // 曲は 120 BPM、960（1 秒）から 60 BPM。元 120 BPM の 2 秒（1920 ティック）のクリップ
        var map = new TempoMap(120, new[] { new TempoChange(960, 60), new TempoChange(3840, 200) });
        TimeMap frames = ClipStretch.BuildMap(Synced(120, 0, 2), map, Rate, 2)!;
        Assert.Equal(3, frames.Count);                           // 終わりより後ろの変化点（3840）は使わない
        Assert.Equal(Rate, frames.ToTarget(Rate), 6);            // 前半はそのまま
        Assert.Equal(3 * Rate, frames.TargetLength, 6);          // 後半は 2 倍の長さ
        Assert.Equal(2 * Rate, frames.SourceLength, 6);
    }

    [Fact]
    public void U_CT_16_最後のフレームより後ろの変化点は使わない()
    {
        // 周波数 10・長さ 0.15 秒 → 1 フレーム。変化点 120 ティック（元 120 BPM で 0.125 秒＝1.25 フレーム）は終わり（144）より前でも使わない
        var map = new TempoMap(120, new[] { new TempoChange(120, 60) });
        TimeMap frames = ClipStretch.BuildMap(Synced(120, 0, 0.15), map, 10, 0.15)!;
        Assert.Equal(2, frames.Count);
        Assert.Equal(1, frames.SourceLength);
    }

    [Fact]
    public void U_CT_17_長さが分からないクリップはフェードアウトを付けない()
    {
        AudioClipData stretched = Sine(0.5);
        var clip = new AudioClipRegion("a.wav", 0, 0) { SourceTempo = 60, FollowTempo = true, FadeInSeconds = 0.1, FadeOutSeconds = 0.1 };
        StretchedClip result = ClipStretch.WithEnvelope(stretched, clip, new TempoMap(120));
        Assert.Equal(0.05, result.Envelope.FadeInSeconds, 6);
        Assert.Equal(0, result.Envelope.FadeOutSeconds);

        // フェードアウトなし（長さは分かる）
        clip.DurationSeconds = 1;
        clip.FadeOutSeconds = 0;
        Assert.Equal(0, ClipStretch.WithEnvelope(stretched, clip, new TempoMap(120)).Envelope.FadeOutSeconds);
    }

    // ───────── 覚えておく部品 ─────────

    [Fact]
    public void U_CT_18_再生用_裏で作り_できたら知らせて次から使う()
    {
        var runner = new QueueRunner();
        var cache = new ClipStretchCache { Runner = runner.Run };
        int rendered = 0;
        cache.Rendered += (_, _) => rendered++;
        AudioClipData data = Sine(1);
        AudioClipRegion clip = Synced(60, 0, 1);
        var map = new TempoMap(120);

        Assert.Throws<ArgumentNullException>(() => cache.GetOrQueue(null!, data, map));
        Assert.Throws<ArgumentNullException>(() => cache.GetOrQueue(clip, null!, map));
        Assert.Throws<ArgumentNullException>(() => cache.GetOrQueue(clip, data, null!));

        Assert.Null(cache.GetOrQueue(clip, data, map));
        Assert.Null(cache.GetOrQueue(clip, data, map));          // 作っている間は二重に頼まない
        Assert.Single(runner.Actions);
        Assert.Equal(1, cache.PendingCount);

        runner.RunAll();
        Assert.Equal(1, rendered);
        Assert.Equal((1, 0), (cache.Count, cache.PendingCount));

        clip.GainDb = -6;                                         // 音量は鍵に入れない（覚えた音に今の音量を付ける）
        StretchedClip hit = cache.GetOrQueue(clip, data, map)!;
        Assert.Equal(0.5, hit.Data.DurationSeconds, 3);
        Assert.Equal(ClipEnvelope.From(clip).Gain, hit.Envelope.Gain);
        Assert.Empty(runner.Actions);

        cache.Clear();
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void U_CT_19_伸び縮みしないクリップは元の音を覚えて_そのまま返す()
    {
        var runner = new QueueRunner();
        var cache = new ClipStretchCache { Runner = runner.Run };
        AudioClipData data = Sine(0.2);
        AudioClipRegion clip = Synced(120, 0, 0.2);
        Assert.Null(cache.GetOrQueue(clip, data, new TempoMap(120)));
        runner.RunAll();
        StretchedClip hit = cache.GetOrQueue(clip, data, new TempoMap(120))!;
        Assert.Same(data, hit.Data);
        Assert.Equal(ClipEnvelope.From(clip), hit.Envelope);
    }

    [Fact]
    public void U_CT_20_作れなかったときは知らせず_次に頼まれたら作り直す()
    {
        var runner = new QueueRunner();
        var cache = new ClipStretchCache { Runner = runner.Run };
        int rendered = 0;
        cache.Rendered += (_, _) => rendered++;

        // 元のテンポはあるが「合わせる」がオフ → 作るときに例外
        var clip = new AudioClipRegion("a.wav", 0, 0.2) { SourceTempo = 60 };
        Assert.Null(cache.GetOrQueue(clip, Sine(0.2), new TempoMap(120)));
        Assert.Throws<ArgumentException>(runner.RunAll);
        Assert.Equal((0, 0, 0), (cache.Count, cache.PendingCount, rendered));
    }

    [Fact]
    public void U_CT_21_既定では裏のスレッドで作る()
    {
        var cache = new ClipStretchCache();
        using var done = new ManualResetEventSlim();
        cache.Rendered += (_, _) => done.Set();
        Assert.Null(cache.GetOrQueue(Synced(60, 0, 0.2), Sine(0.2), new TempoMap(120)));
        Assert.True(done.Wait(TimeSpan.FromSeconds(30)));
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public void U_CT_22_書き出し用_その場で作って覚え_次は覚えた音を使う()
    {
        var cache = new ClipStretchCache();
        AudioClipData data = Sine(1);
        AudioClipRegion clip = Synced(60, 0, 1);
        var map = new TempoMap(120);
        Assert.Throws<ArgumentNullException>(() => cache.GetOrRender(null!, data, map));
        Assert.Throws<ArgumentNullException>(() => cache.GetOrRender(clip, null!, map));
        Assert.Throws<ArgumentNullException>(() => cache.GetOrRender(clip, data, null!));

        StretchedClip first = cache.GetOrRender(clip, data, map);
        StretchedClip second = cache.GetOrRender(clip, data, map);
        Assert.Same(first.Data, second.Data);
        Assert.Equal(1, cache.Count);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => cache.GetOrRender(Synced(50, 0, 1), data, map, cts.Token));
    }

    [Fact]
    public void U_CT_23_覚える数が上限を超えたら全部捨てて覚え直す()
    {
        var cache = new ClipStretchCache();
        var map = new TempoMap(120);
        for (int i = 0; i < ClipStretchCache.MaxEntries; i++)
        {
            cache.GetOrRender(Synced(120, 0, 0.01), Sine(0.01), map);
        }

        Assert.Equal(ClipStretchCache.MaxEntries, cache.Count);
        cache.GetOrRender(Synced(120, 0, 0.01), Sine(0.01), map);
        Assert.Equal(1, cache.Count);
    }

    // ───────── 再生データ ─────────

    [Fact]
    public void U_CT_24_再生データ_合わせるクリップは伸び縮みさせた音を使う()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks.Clear();
        p.Tracks.Add(new SequencerTrack { Name = "音声", Kind = TrackKind.Audio });
        AudioClipRegion synced = Synced(60, 0, 1);
        var plain = new AudioClipRegion("b.wav", 960, 1);
        p.Tracks[0].Clips.Add(synced);
        p.Tracks[0].Clips.Add(plain);
        AudioClipData original = Sine(1);
        var stretchedData = new StretchedClip(Sine(0.5), new ClipEnvelope(0, 0.5, 0, 0, 1f));
        var asked = new List<AudioClipRegion>();
        ISynthesizer[] synths = { new FakeSynth() };

        // 伸び縮みさせた音ができている：合わせるクリップだけ使う（合わせないクリップには頼まない）
        PlaybackSnapshot s = PlaybackSnapshot.Build(p, synths, clipData: _ => original, stretched: (c, _) =>
        {
            asked.Add(c);
            return stretchedData;
        });
        Assert.Same(stretchedData.Data, s.Tracks[0].Clips[0].Data);
        Assert.Equal(stretchedData.Envelope, s.Tracks[0].Clips[0].Envelope);
        Assert.Same(original, s.Tracks[0].Clips[1].Data);
        Assert.Equal(new[] { synced }, asked);

        // まだできていない：元の速さで鳴らす
        s = PlaybackSnapshot.Build(p, synths, clipData: _ => original, stretched: (_, _) => null);
        Assert.Same(original, s.Tracks[0].Clips[0].Data);
        Assert.Equal(ClipEnvelope.From(synced), s.Tracks[0].Clips[0].Envelope);

        // 伸び縮みの手段なし
        s = PlaybackSnapshot.Build(p, synths, clipData: _ => original);
        Assert.Same(original, s.Tracks[0].Clips[0].Data);
    }
}
