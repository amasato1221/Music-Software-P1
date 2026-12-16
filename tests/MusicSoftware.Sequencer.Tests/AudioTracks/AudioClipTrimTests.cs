using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests.AudioTracks;

/// <summary>
/// 音声クリップの切る・縮める・フェード・音量（Issue #116）のテスト。
/// テンポ 120・480 ティック/拍なので 1 秒＝960 ティック。ピアノロールの初期表示は 0.1 ピクセル/ティック、グリッドは 120 ティック。
/// 1 秒のクリップを 480 に置くと x=48～144。クリップの上端の帯は y&lt;18（余白 6＋帯 12）。
/// </summary>
public sealed class AudioClipTrimTests : IDisposable
{
    private const double Body = 50;
    private const double Band = 10;

    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    private AudioClipEditor E => Vm.AudioClipEditor;

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    private static double X(long tick) => tick * 0.1;

    /// <summary>1 秒の音声トラックを 480 に置いて選ぶ。</summary>
    private AudioClipRegion AddClip(long start = 480, double seconds = 1)
    {
        string wav = AudioTrackTestData.WriteWav(_dir.File("a.wav"), seconds);
        Assert.Equal(1, Vm.AddAudioTracks(new[] { new AudioTrackSource("", wav, start) }).Added);
        return Vm.Document.SelectedTrack!.Clips[0];
    }

    private static AudioClipData Ramp(int frames)
    {
        var stereo = new float[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            stereo[f * 2] = f;
            stereo[(f * 2) + 1] = -f;
        }

        return new AudioClipData(stereo, 1000);
    }

    // ───────── モデル ─────────

    [Fact]
    public void モデル_状態の読み書きと複製_dB()
    {
        var clip = new AudioClipRegion("a.wav", 10, 2, "名") { OffsetSeconds = 0.5, FadeInSeconds = 0.1, FadeOutSeconds = 0.2, GainDb = -6 };
        Assert.Equal(new AudioClipState(10, 0.5, 2, 0.1, 0.2, -6), clip.State);
        AudioClipRegion copy = clip.Clone();
        Assert.Equal(clip.State, copy.State);
        Assert.Equal(("a.wav", "名"), (copy.FilePath, copy.Name));
        copy.State = new AudioClipState(1, 2, 3, 4, 5, 6);
        Assert.Equal((1L, 2.0, 3.0, 4.0, 5.0, 6.0), (copy.StartTick, copy.OffsetSeconds, copy.DurationSeconds, copy.FadeInSeconds, copy.FadeOutSeconds, copy.GainDb));
        Assert.Equal(1, AudioClipRegion.DbToLinear(0));
        Assert.Equal(0.5, AudioClipRegion.DbToLinear(-6.0206), 4);
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(0.25, 0.25)]
    public void モデル_直す_数でない値と負の値は0(double value, double expected)
    {
        var clip = new AudioClipRegion { DurationSeconds = value, OffsetSeconds = value, FadeInSeconds = value, FadeOutSeconds = value };
        clip.Normalize();
        Assert.Equal(expected, clip.DurationSeconds);
        Assert.Equal(expected, clip.OffsetSeconds);

        // 長さが 0 ならフェードは直さない、長さがあればフェードイン→フェードアウトの順に長さに収める
        Assert.Equal(expected, clip.FadeInSeconds);
        Assert.Equal(0, clip.FadeOutSeconds);
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(-100, AudioClipRegion.MinGainDb)]
    [InlineData(100, AudioClipRegion.MaxGainDb)]
    [InlineData(-3.5, -3.5)]
    public void モデル_直す_音量は範囲に収める(double db, double expected)
    {
        var clip = new AudioClipRegion { GainDb = db };
        clip.Normalize();
        Assert.Equal(expected, clip.GainDb);
    }

    [Fact]
    public void モデル_直す_長さが0ならフェードはそのまま()
    {
        var clip = new AudioClipRegion { FadeInSeconds = 5, FadeOutSeconds = 5 };
        clip.Normalize();
        Assert.Equal((5.0, 5.0), (clip.FadeInSeconds, clip.FadeOutSeconds));
    }

    [Theory]
    // 使い始め, 長さ, ファイルの長さ → 使い始め, 長さ
    [InlineData(0.5, 1, 3, 0.5, 1)]     // 収まっている（長さ<=0:F, 残りより長い:F）
    [InlineData(0.5, 0, 3, 0.5, 2.5)]   // 長さ不明（T, F）→ 残り全部
    [InlineData(0.5, 5, 3, 0.5, 2.5)]   // 残りより長い（F, T）
    [InlineData(3, 1, 3, 0, 1)]         // 使い始めがファイルの外 → 頭へ
    [InlineData(1, 1, -2, 0, 0)]        // ファイルの長さが負 → 0
    public void モデル_ファイルの長さに合わせる(double offset, double duration, double source, double expectedOffset, double expectedDuration)
    {
        var clip = new AudioClipRegion { OffsetSeconds = offset, DurationSeconds = duration, FadeInSeconds = 9, FadeOutSeconds = 9 };
        clip.FitToSource(source);
        Assert.Equal(expectedOffset, clip.OffsetSeconds, 9);
        Assert.Equal(expectedDuration, clip.DurationSeconds, 9);
        Assert.Equal(expectedDuration, clip.FadeInSeconds, 9);
        Assert.Equal(0, clip.FadeOutSeconds, 9);
    }

    [Fact]
    public void モデル_フェードは長さに収める()
    {
        var clip = new AudioClipRegion { DurationSeconds = 1, FadeInSeconds = 0.3, FadeOutSeconds = 0.9 };
        clip.ClampFades();
        Assert.Equal((0.3, 0.7), (clip.FadeInSeconds, Math.Round(clip.FadeOutSeconds, 9)));
        clip.FadeInSeconds = -1;
        clip.ClampFades();
        Assert.Equal(0, clip.FadeInSeconds);
    }

    [Fact]
    public void 保存_使い始め_フェード_音量を保存して読み戻す_状態は保存しない()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        var audio = new SequencerTrack { Kind = TrackKind.Audio };
        audio.Clips.Add(new AudioClipRegion("C:/a.wav", 0, 2) { OffsetSeconds = 0.5, FadeInSeconds = 0.25, FadeOutSeconds = 0.5, GainDb = -3 });
        p.Tracks.Add(audio);
        string json = ProjectSerializer.Serialize(p);
        Assert.DoesNotContain("\"state\"", json, StringComparison.Ordinal);
        Assert.Contains("\"version\": 2", json, StringComparison.Ordinal);
        AudioClipRegion back = ProjectSerializer.Deserialize(json).Tracks[1].Clips[0];
        Assert.Equal(new AudioClipState(0, 0.5, 2, 0.25, 0.5, -3), back.State);
    }

    [Fact]
    public void 保存_項目のない古いファイルは元のまま_範囲外の値は直す()
    {
        const string json = """
        { "version": 2, "tracks": [ { "name": "音声", "kind": 1, "clips": [
            { "filePath": "a.wav", "startTick": 0, "durationSeconds": 1 },
            { "filePath": "b.wav", "startTick": 0, "durationSeconds": 1, "offsetSeconds": -1, "fadeInSeconds": 0.8, "fadeOutSeconds": 0.8, "gainDb": 99 }
        ] } ] }
        """;
        List<AudioClipRegion> clips = ProjectSerializer.Deserialize(json).Tracks[0].Clips;
        Assert.Equal(new AudioClipState(0, 0, 1, 0, 0, 0), clips[0].State);
        Assert.Equal(0, clips[1].OffsetSeconds);
        Assert.Equal(0.8, clips[1].FadeInSeconds);
        Assert.Equal(0.2, clips[1].FadeOutSeconds, 9);
        Assert.Equal(AudioClipRegion.MaxGainDb, clips[1].GainDb);
    }

    // ───────── 鳴らし方 ─────────

    [Fact]
    public void 鳴らし方_クリップから作る_長さ不明は残り全部()
    {
        Assert.Throws<ArgumentNullException>(() => ClipEnvelope.From(null!));
        ClipEnvelope e = ClipEnvelope.From(new AudioClipRegion { OffsetSeconds = 1, DurationSeconds = 2, FadeInSeconds = 0.1, FadeOutSeconds = 0.2, GainDb = -6.0206 });
        Assert.Equal((1.0, 2.0, 0.1, 0.2), (e.OffsetSeconds, e.LengthSeconds, e.FadeInSeconds, e.FadeOutSeconds));
        Assert.Equal(0.5f, e.Gain, 3);
        Assert.Equal(double.PositiveInfinity, ClipEnvelope.From(new AudioClipRegion()).LengthSeconds);
        Assert.Equal(new ClipEnvelope(0, double.PositiveInfinity, 0, 0, 1f), ClipEnvelope.Whole);
    }

    [Theory]
    // フェードイン 0.2・フェードアウト 0.4・長さ 1・音量 0.5
    [InlineData(-0.01, 0)]      // 範囲の前
    [InlineData(1.0, 0)]        // 範囲の後（ちょうど終わり）
    [InlineData(0.1, 0.25)]     // フェードイン中（F>0:T, t<F:T）
    [InlineData(0.5, 0.5)]      // どちらのフェードでもない（t<F:F、残り<F:F）
    [InlineData(0.8, 0.25)]     // フェードアウト中（F>0:T, 残り<F:T）
    public void 鳴らし方_位置ごとの倍率(double t, double expected)
    {
        var e = new ClipEnvelope(0, 1, 0.2, 0.4, 0.5f);
        Assert.Equal(expected, e.GainAt(t, 1), 5);
    }

    [Fact]
    public void 鳴らし方_フェードが0なら掛けない()
    {
        // F>0:F の組み合わせ（t は 0、残りも 0 に近い）
        var e = new ClipEnvelope(0, 1, 0, 0, 0.5f);
        Assert.Equal(0.5f, e.GainAt(0, 1));
        Assert.Equal(0.5f, e.GainAt(0.999, 1));
    }

    [Fact]
    public void 音声データ_範囲の音を倍率を掛けて足す()
    {
        AudioClipData data = Ramp(100); // 1000Hz・0.1秒、値＝フレーム番号
        var env = new ClipEnvelope(0.02, 0.05, 0, 0, 2f);
        var buf = new float[10 * 2];

        // 範囲の頭の 3 フレーム前から：前の 3 つは足さない、その後はファイルの 20 フレーム目から
        data.MixRegion(buf, -0.003, 1000, env);
        Assert.Equal(new float[] { 0, 0, 0 }, new[] { buf[0], buf[2], buf[4] });
        Assert.Equal(40f, buf[3 * 2]);
        Assert.Equal(-40f, buf[(3 * 2) + 1]);
        Assert.Equal(52f, buf[9 * 2]);

        // 範囲の終わり（0.05秒＝50フレーム）を過ぎたら足さない
        Array.Clear(buf);
        data.MixRegion(buf, 0.045, 1000, env);
        Assert.Equal(2f * (20 + 49), buf[4 * 2]);
        Assert.Equal(0f, buf[6 * 2]);
        Assert.Equal(0f, buf[9 * 2]);

        // 長さはファイルの残りまで（使い始め 0.09 秒なら 10 フレーム）
        Array.Clear(buf);
        data.MixRegion(buf, 0, 1000, new ClipEnvelope(0.09, 10, 0, 0, 1f));
        Assert.Equal(99f, buf[9 * 2]);

        // 周波数が違う・位置が半端なら直線で補う（出力 2000Hz → 半フレームずつ）
        Array.Clear(buf);
        data.MixRegion(buf, 0, 2000, ClipEnvelope.Whole);
        Assert.Equal(new float[] { 0, 0.5f, 1, 1.5f }, new[] { buf[0], buf[2], buf[4], buf[6] });
    }

    [Theory]
    [InlineData(0, 100, 1000)]  // 出力が空
    [InlineData(4, 0, 1000)]    // データが空
    [InlineData(4, 100, 0)]     // 周波数が 0
    public void 音声データ_範囲の音_何もしない場合(int outputFrames, int dataFrames, int rate)
    {
        var buf = new float[outputFrames * 2];
        new AudioClipData(new float[dataFrames * 2], 1000).MixRegion(buf, 0, rate, ClipEnvelope.Whole);
        Assert.All(buf, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 再生_使う範囲だけを音量とフェードを掛けて鳴らす()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        var audio = new SequencerTrack { Kind = TrackKind.Audio, Volume = 1f, Pan = 0.5f };
        var stereo = new float[48000 * 2];
        for (int f = 0; f < 48000; f++)
        {
            stereo[f * 2] = f < 24000 ? 0.1f : 0.4f;
            stereo[(f * 2) + 1] = stereo[f * 2];
        }

        var data = new AudioClipData(stereo, 48000);
        // ファイルの 0.5 秒から 0.25 秒だけ、-6 dB
        audio.Clips.Add(new AudioClipRegion("a.wav", 0, 0.25) { OffsetSeconds = 0.5, GainDb = -6.0206 });
        p.Tracks[0] = audio;
        PlaybackSnapshot snapshot = PlaybackSnapshot.Build(p, new ISynthesizer[] { new SilentSynthesizer() }, clipData: _ => data);
        PlaybackClip clip = Assert.Single(snapshot.Tracks[0].Clips);
        Assert.Equal(0.25, clip.LengthSeconds, 9);
        Assert.Equal(1, new PlaybackClip(0, data).LengthSeconds, 9);

        var player = new SequencePlayer(new TransportClock());
        player.SetSnapshot(snapshot);
        player.Start(0);
        var buf = new float[13000 * 2];
        player.Read(buf);
        Assert.Equal(0.2f, buf[100 * 2], 3);
        Assert.Equal(0.2f, buf[11900 * 2], 3);
        Assert.Equal(0f, buf[12100 * 2]);
    }

    [Fact]
    public void 再生_使い始めがファイルより後なら鳴る長さは0()
    {
        var data = new AudioClipData(new float[200], 48000);
        Assert.Equal(0, new PlaybackClip(0, data) { Envelope = new ClipEnvelope(5, 1, 0, 0, 1f) }.LengthSeconds);
    }

    // ───────── 操作（元に戻す） ─────────

    [Fact]
    public void 操作_値の変更と元に戻す_引数の検査()
    {
        var clip = new AudioClipRegion("a.wav", 0, 1);
        Assert.Throws<ArgumentNullException>(() => new ChangeClipCommand(null!, default, default, "x"));
        Assert.ThrowsAny<ArgumentException>(() => new ChangeClipCommand(clip, default, default, " "));
        Assert.ThrowsAny<ArgumentException>(() => new ChangeClipCommand(clip, default, default, null!));

        AudioClipState before = clip.State;
        AudioClipState after = before with { OffsetSeconds = 0.5, DurationSeconds = 0.5, GainDb = 3 };
        var command = new ChangeClipCommand(clip, before, after, "名前");
        Assert.Equal("名前", command.Name);
        command.Execute();
        Assert.Equal(after, clip.State);
        command.Undo();
        Assert.Equal(before, clip.State);
    }

    [Fact]
    public void 操作_分割_前半は縮め後半は後ろに入れる_フェードは外側だけ残す()
    {
        var track = new SequencerTrack { Kind = TrackKind.Audio };
        var clip = new AudioClipRegion("a.wav", 480, 1, "名") { OffsetSeconds = 0.5, FadeInSeconds = 0.4, FadeOutSeconds = 0.8, GainDb = -2 };
        var other = new AudioClipRegion("b.wav", 0, 1);
        track.Clips.AddRange(new[] { clip, other });

        var split = new SplitClipCommand(track, clip, 720, 0.25);
        Assert.Equal("音声クリップの分割", split.Name);
        split.Execute();
        Assert.Equal(new[] { clip, split.Right, other }, track.Clips);
        Assert.Equal(new AudioClipState(480, 0.5, 0.25, 0.25, 0, -2), clip.State);
        Assert.Equal(new AudioClipState(720, 0.75, 0.75, 0, 0.75, -2), split.Right.State);
        Assert.Equal(("a.wav", "名"), (split.Right.FilePath, split.Right.Name));

        split.Undo();
        Assert.Equal(new[] { clip, other }, track.Clips);
        Assert.Equal(new AudioClipState(480, 0.5, 1, 0.4, 0.8, -2), clip.State);

        // トラックに見つからなければ最後に入れる
        track.Clips.Remove(clip);
        split.Execute();
        Assert.Same(split.Right, track.Clips[^1]);
    }

    [Theory]
    [InlineData(0)]               // 0 より大きい：F
    [InlineData(1)]               // 長さより短い：F
    [InlineData(double.NaN)]      // どちらも F
    public void 操作_分割_範囲外の位置と引数の検査(double seconds)
    {
        var track = new SequencerTrack();
        var clip = new AudioClipRegion("a.wav", 0, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SplitClipCommand(track, clip, 0, seconds));
        Assert.Throws<ArgumentNullException>(() => new SplitClipCommand(null!, clip, 0, 0.5));
        Assert.Throws<ArgumentNullException>(() => new SplitClipCommand(track, null!, 0, 0.5));
    }

    // ───────── 押した場所 ─────────

    [Theory]
    [InlineData(10, Body, ClipPart.None)]          // クリップの外
    [InlineData(49, Band, ClipPart.FadeIn)]         // 上端・フェードインのつまみ（頭）
    [InlineData(142, Band, ClipPart.FadeOut)]       // 上端・フェードアウトのつまみ（終わり）
    [InlineData(96, Band, ClipPart.Gain)]           // 上端・つまみ以外
    [InlineData(96, 17.9, ClipPart.Gain)]           // 帯の下端ぎりぎり
    [InlineData(49, Body, ClipPart.TrimStart)]      // 幅あり:T・左端から 6 以内:T
    [InlineData(55, Body, ClipPart.Move)]           // 幅あり:T・左端から 6 以内:F（7）
    [InlineData(143, Body, ClipPart.TrimEnd)]       // 幅あり:T・右端から 6 以内:T
    [InlineData(137, Body, ClipPart.Move)]          // 幅あり:T・右端から 6 以内:F（7）
    [InlineData(96, 18, ClipPart.Move)]             // 帯の下
    public void 押した場所_幅のあるクリップ(double x, double y, ClipPart expected)
    {
        AddClip();
        Assert.Equal(expected, E.PartAt(x, y));
    }

    [Fact]
    public void 押した場所_狭いクリップは端も移動_つまみが重なればフェードインが先()
    {
        // 0.01 秒（10 ティック＝1ピクセル）→ 幅あり:F
        AudioClipRegion clip = AddClip();
        clip.DurationSeconds = 0.01;
        Assert.Equal(ClipPart.Move, E.PartAt(48.1, Body));    // 左端から 6 以内:T でも幅なし
        clip.DurationSeconds = 0.15;                          // 144 ティック＝14.4 ピクセル（18 以下）
        Assert.Equal(ClipPart.Move, E.PartAt(62, Body));      // 右端から 6 以内:T でも幅なし
        Assert.Equal(ClipPart.FadeIn, E.PartAt(50, Band));    // 両方のつまみが近い
    }

    [Fact]
    public void 押した場所_MIDIトラックでは何もない()
    {
        Assert.Equal(ClipPart.None, E.PartAt(10, Body));
        Assert.False(E.MouseDown(10, Body));
        Assert.False(E.DoubleClick(10, Band));
        Assert.False(E.SplitAt(480));
        Assert.Equal(ClipPart.None, E.DraggingPart);
        Assert.Throws<ArgumentNullException>(() => E.Display(null!));
    }

    // ───────── 左端 ─────────

    [Fact]
    public void 左端_縮めるとファイルの使い始めが進み終わりは動かない_元に戻せる()
    {
        AudioClipRegion clip = AddClip();
        Assert.True(E.MouseDown(49, Body));
        Assert.Equal(ClipPart.TrimStart, E.DraggingPart);

        // 490 → 735：245 ティック右 → 725 → グリッドで 720
        E.MouseMove(X(735), Body);
        Assert.Equal(new AudioClipState(720, 0.25, 0.75, 0, 0, 0), E.Display(clip));
        Assert.Equal(1440, E.DisplayEndTick(clip));
        Assert.Equal(480, clip.StartTick);

        Assert.True(E.MouseUp());
        Assert.Equal(new AudioClipState(720, 0.25, 0.75, 0, 0, 0), clip.State);
        Assert.Equal("音声クリップの長さ変更", Vm.Document.History.UndoName);
        Assert.True(Vm.Undo());
        Assert.Equal(new AudioClipState(480, 0, 1, 0, 0, 0), clip.State);
    }

    [Fact]
    public void 左端_ファイルの頭より前と0より前には行かない_最短の長さを残す()
    {
        AudioClipRegion clip = AddClip();

        // 使い始め 0：左へは伸ばせない
        E.MouseDown(49, Body);
        E.MouseMove(X(100), Body);
        Assert.Equal(480, E.DisplayStartTick(clip));
        Assert.False(E.MouseUp());

        // 使い始め 0.25 秒（240 ティック）：480 まで戻せる
        clip.State = new AudioClipState(720, 0.25, 0.75, 0, 0, 0);
        E.MouseDown(73, Body);
        E.MouseMove(X(0), Body);
        Assert.Equal(new AudioClipState(480, 0, 1, 0, 0, 0), E.Display(clip));
        E.CancelDrag();

        // 置いた位置が頭に近ければ 0 で止まる（使い始めは 1 秒分残っていても）
        clip.State = new AudioClipState(120, 1, 0.5, 0, 0, 0);
        E.MouseDown(X(130), Body);
        E.MouseMove(-1000, Body);
        AudioClipState shown = E.Display(clip);
        Assert.Equal(0, shown.StartTick);
        Assert.Equal(0.875, shown.OffsetSeconds, 9);
        Assert.Equal(0.625, shown.DurationSeconds, 9);
        E.CancelDrag();

        // 右へいくら動かしても最短の長さ（0.01 秒）は残す（フェードも収める）
        clip.State = new AudioClipState(480, 0, 1, 0.5, 0.5, 0);
        E.MouseDown(49, Body);
        E.MouseMove(10000, Body);
        shown = E.Display(clip);
        Assert.Equal(480 + 950, shown.StartTick);
        Assert.True(shown.DurationSeconds >= AudioClipEditor.MinClipSeconds);
        Assert.True(shown.FadeInSeconds + shown.FadeOutSeconds <= shown.DurationSeconds + 1e-9);
        E.CancelDrag();
    }

    // ───────── 右端 ─────────

    [Fact]
    public void 右端_縮めて戻す_ファイルの長さまで_元に戻せる()
    {
        AudioClipRegion clip = AddClip();
        Assert.True(E.MouseDown(143, Body));
        Assert.Equal(ClipPart.TrimEnd, E.DraggingPart);

        // 1430 → 1200：終わり 1440 - 230 = 1210 → 1200
        E.MouseMove(X(1200), Body);
        Assert.Equal(0.75, E.Display(clip).DurationSeconds, 9);
        Assert.Equal(1200, E.DisplayEndTick(clip));
        Assert.True(E.MouseUp());
        Assert.Equal("音声クリップの長さ変更", Vm.Document.History.UndoName);

        // 伸ばすのはファイルの長さ（1 秒）まで
        E.MouseDown(X(1190), Body);
        E.MouseMove(X(5000), Body);
        Assert.Equal(1, E.Display(clip).DurationSeconds, 9);
        E.MouseUp();

        Vm.Undo();
        Assert.Equal(0.75, clip.DurationSeconds, 9);
        Vm.Undo();
        Assert.Equal(1, clip.DurationSeconds, 9);
    }

    [Fact]
    public void 右端_ファイルの長さが分からなければ今の長さまで_最短の長さを残す()
    {
        AudioClipRegion clip = AddClip();
        clip.DurationSeconds = 0.5; // 480～960

        // 読み込み手段がない
        E.SourceSeconds = null;
        E.MouseDown(X(950), Body);
        E.MouseMove(X(3000), Body);
        Assert.Equal(0.5, E.Display(clip).DurationSeconds, 9);
        E.CancelDrag();

        // 読めない
        E.SourceSeconds = _ => null;
        E.MouseDown(X(950), Body);
        E.MouseMove(X(3000), Body);
        Assert.Equal(0.5, E.Display(clip).DurationSeconds, 9);

        // 頭より左へ動かしても最短の長さは残す
        E.MouseMove(-1000, Body);
        Assert.Equal(AudioClipEditor.MinClipSeconds, E.Display(clip).DurationSeconds, 9);
        E.CancelDrag();

        // ファイルが今の長さより短くなっていても、今の長さまでは戻せる
        E.SourceSeconds = _ => 0.1;
        E.MouseDown(X(950), Body);
        E.MouseMove(X(950), Body);
        Assert.Equal(0.5, E.Display(clip).DurationSeconds, 9);
        Assert.False(E.MouseUp());
    }

    // ───────── フェード ─────────

    [Fact]
    public void フェード_つまみをドラッグ_長さに収める_元に戻せる()
    {
        AudioClipRegion clip = AddClip();

        // フェードイン：720 で 0.25 秒（グリッドには合わせない）
        E.MouseDown(49, Band);
        Assert.Equal(ClipPart.FadeIn, E.DraggingPart);
        E.MouseMove(X(725), Band);
        Assert.Equal(245 / 960.0, E.Display(clip).FadeInSeconds, 9);
        E.MouseMove(-100, Band);
        Assert.Equal(0, E.Display(clip).FadeInSeconds);
        E.MouseMove(X(720), Band);
        Assert.True(E.MouseUp());
        Assert.Equal("音声クリップのフェード", Vm.Document.History.UndoName);

        // フェードアウト：1200 で 0.25 秒、フェードインと合わせて長さまで
        E.MouseDown(142, Band);
        Assert.Equal(ClipPart.FadeOut, E.DraggingPart);
        E.MouseMove(X(1200), Band);
        Assert.Equal(0.25, E.Display(clip).FadeOutSeconds, 9);
        E.MouseMove(-1000, Band);
        Assert.Equal(0.75, E.Display(clip).FadeOutSeconds, 9);
        E.MouseMove(10000, Band);
        Assert.Equal(0, E.Display(clip).FadeOutSeconds);
        E.MouseMove(X(1200), Band);
        E.MouseUp();
        Assert.Equal((0.25, 0.25), (clip.FadeInSeconds, Math.Round(clip.FadeOutSeconds, 9)));

        // フェードインもフェードアウトの残りまで
        E.MouseDown(X(720) + 1, Band);
        E.MouseMove(10000, Band);
        Assert.Equal(0.75, E.Display(clip).FadeInSeconds, 9);
        E.CancelDrag();

        Vm.Undo();
        Assert.Equal(0, clip.FadeOutSeconds);
        Vm.Undo();
        Assert.Equal(0, clip.FadeInSeconds);
    }

    // ───────── 音量 ─────────

    [Fact]
    public void 音量_上下にドラッグ_範囲に収める_元に戻せる()
    {
        AudioClipRegion clip = AddClip();
        E.MouseDown(96, Band);
        Assert.Equal(ClipPart.Gain, E.DraggingPart);
        E.MouseMove(96, Band - 8);          // 8 ピクセル上 → +2 dB
        Assert.Equal(2, E.Display(clip).GainDb);
        E.MouseMove(96, Band + 1);          // 1 ピクセル下 → -0.25 → 0.1 dB 単位に丸めて -0.2（偶数への丸め）
        Assert.Equal(-0.2, E.Display(clip).GainDb, 9);
        E.MouseMove(96, -10000);
        Assert.Equal(AudioClipRegion.MaxGainDb, E.Display(clip).GainDb);
        E.MouseMove(96, 10000);
        Assert.Equal(AudioClipRegion.MinGainDb, E.Display(clip).GainDb);

        // y を渡さない動かし方は押したときの高さとみなす（音量は元のまま）
        E.MouseMove(120);
        Assert.Equal(0, E.Display(clip).GainDb);

        E.MouseMove(96, Band - 8);
        Assert.True(E.MouseUp());
        Assert.Equal(2, clip.GainDb);
        Assert.Equal("音声クリップの音量", Vm.Document.History.UndoName);
        Vm.Undo();
        Assert.Equal(0, clip.GainDb);
    }

    [Fact]
    public void 音量_ダブルクリックで0dBに戻す()
    {
        AudioClipRegion clip = AddClip();

        // クリップの外・帯以外は何もしない
        Assert.False(E.DoubleClick(10, Band));
        Assert.False(E.DoubleClick(96, Body));

        // 0 dB なら選ぶだけ
        Assert.False(E.DoubleClick(96, Band));
        Assert.Same(clip, E.Selected);
        Assert.Equal("音声トラックの追加", Vm.Document.History.UndoName);

        clip.GainDb = -5;
        E.MouseDown(96, Band);
        Assert.True(E.DoubleClick(96, Band));
        Assert.False(E.IsDragging);
        Assert.Equal(0, clip.GainDb);
        Assert.Equal("音声クリップの音量", Vm.Document.History.UndoName);
        Vm.Undo();
        Assert.Equal(-5, clip.GainDb);
    }

    // ───────── 分割 ─────────

    [Fact]
    public void 分割_選択中のクリップを再生位置で分け後半を選ぶ_元に戻せる()
    {
        AudioClipRegion clip = AddClip();
        SequencerTrack track = Vm.Document.SelectedTrack!;
        var cover = new AudioClipRegion("b.wav", 1200, 1); // 1200～2160（後に置いた＝上）
        track.Clips.Add(cover);

        // 選択中のクリップが位置をまたいでいればそれを分ける
        E.MouseDown(X(600));
        E.MouseUp();
        Assert.Same(clip, E.Selected);
        Assert.True(E.SplitAt(720));
        Assert.Equal(3, track.Clips.Count);
        AudioClipRegion right = track.Clips[1];
        Assert.Same(right, E.Selected);
        Assert.Equal(new AudioClipState(720, 0.25, 0.75, 0, 0, 0), right.State);
        Assert.Equal(0.25, clip.DurationSeconds, 9);
        Assert.Equal("音声クリップの分割", Vm.Document.History.UndoName);

        // 選択中のクリップ（後半 720～1440）がまたいでいなければ、またいでいるクリップを分ける
        Assert.True(E.SplitAt(1920));
        Assert.Equal(4, track.Clips.Count);
        Assert.Equal(0.75, cover.DurationSeconds, 9);

        Vm.Undo();
        Vm.Undo();
        Assert.Equal(new[] { clip, cover }, track.Clips);
        Assert.Equal(1, clip.DurationSeconds);
    }

    [Theory]
    [InlineData(480)]   // 頭ちょうど
    [InlineData(1440)]  // 終わりちょうど
    [InlineData(2000)]  // 外
    public void 分割_端ちょうどと外では分けない(long tick)
    {
        AddClip();
        Assert.False(E.SplitAt(tick));
        Assert.Single(Vm.Document.SelectedTrack!.Clips);
    }

    [Fact]
    public void 分割_1ティックに満たないクリップは分けない_最後のティックでは分ける()
    {
        AudioClipRegion clip = AddClip();
        clip.DurationSeconds = 0.0005; // 0.48 ティック → 終わりは 481（中のティックがない）
        Assert.False(E.SplitAt(480));
        Assert.False(E.SplitAt(481));
        clip.DurationSeconds = 2.5 / 960; // 2.5 ティック → 終わりは 483、482 は使う長さより前
        Assert.True(E.SplitAt(482));
        Assert.Equal(0.5 / 960, Vm.Document.SelectedTrack!.Clips[1].DurationSeconds, 12);
    }

    [Fact]
    public void 音声データ_そのまま足す場合もデータの終わりで止まる()
    {
        var buf = new float[10 * 2];
        Ramp(5).MixInto(buf, 0, 1000);
        Assert.Equal(4f, buf[4 * 2]);
        Assert.Equal(0f, buf[5 * 2]);
    }

    // ───────── シーケンサー画面 ─────────

    [Fact]
    public void 画面_CtrlTで再生位置で分割_なければ知らせる_MIDIトラックでは使わない()
    {
        AddClip();
        Vm.Seek(960);
        Assert.True(Vm.HandleKey(new KeyInput("T", true, false, true, false, false)));
        Assert.Equal(2, Vm.Document.SelectedTrack!.Clips.Count);

        _env.Status.Messages.Clear();
        Vm.Seek(5000);
        Assert.False(Vm.SplitClipAtPosition());
        Assert.Contains(_env.Status.Messages, m => m.Contains("再生位置にかかっている音声クリップがありません", StringComparison.Ordinal));

        Vm.Document.SelectedTrackIndex = 0;
        Assert.False(Vm.HandleKey(new KeyInput("T", true, false, true, false, false)));
    }

    [Fact]
    public void 画面_ファイルの長さを右端の上限に使う_読み直しで使い始めは保つ()
    {
        AudioClipRegion clip = AddClip(seconds: 2);
        Assert.Equal(2, E.SourceSeconds!(clip)!.Value, 3);
        Assert.Null(E.SourceSeconds!(new AudioClipRegion(_dir.File("none.wav"), 0, 1)));

        clip.OffsetSeconds = 0.5;
        clip.DurationSeconds = 0.5;
        Assert.Equal(0, Vm.RefreshClipDurations());
        Assert.Equal((0.5, 0.5), (clip.OffsetSeconds, clip.DurationSeconds));

        clip.DurationSeconds = 0;
        Vm.RefreshClipDurations();
        Assert.Equal(1.5, clip.DurationSeconds, 3);
    }

    [Fact]
    public void 表示_名前と波形の倍率と説明()
    {
        Assert.Equal("声", ClipHints.Label("声", 0));
        Assert.Equal("声（+3.0 dB）", ClipHints.Label("声", 3));
        Assert.Equal("声（-6.5 dB）", ClipHints.Label("声", -6.5));
        Assert.Equal(1, ClipHints.WaveScale(0));
        Assert.Equal(0.5, ClipHints.WaveScale(-6.0206), 4);
        Assert.Contains("Ctrl+T：分割", ClipHints.Lines);
        Assert.Equal("音声クリップの長さ変更", AudioClipEditor.CommandName(ClipPart.TrimEnd));
        Assert.Equal("音声クリップのフェード", AudioClipEditor.CommandName(ClipPart.FadeOut));
        Assert.Equal("音声クリップの音量", AudioClipEditor.CommandName(ClipPart.Gain));
    }
}
