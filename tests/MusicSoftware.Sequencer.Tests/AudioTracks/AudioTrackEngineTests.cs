using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests.AudioTracks;

/// <summary>
/// 音声トラックの土台（音声データ・読み込み・音を出さない楽器・モデル・保存・再生・書き出し）のテスト。
/// テンポ120では 1ティック＝1/960秒＝50サンプル（48kHz）。
/// </summary>
public sealed class AudioTrackEngineTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private static AudioClipData Data(params float[] stereo) => new(stereo, 48000);

    // ───────── AudioClipData ─────────

    [Fact]
    public void 音声データ_作成の引数の検査()
    {
        Assert.Throws<ArgumentNullException>(() => new AudioClipData(null!, 48000));
        Assert.Throws<ArgumentException>(() => new AudioClipData(new float[3], 48000));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AudioClipData(new float[2], 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AudioClipData(new float[2], -1));
    }

    [Fact]
    public void 音声データ_長さとピーク()
    {
        // 300フレーム：1つ目のピークは 256 フレーム、2つ目は残り 44 フレーム
        var stereo = new float[600];
        stereo[10] = 0.3f;      // 5フレーム目 左
        stereo[11] = -0.6f;     // 5フレーム目 右（絶対値で比べる）
        stereo[2 * 280] = 2f;   // 280フレーム目は 1 を超えるので 1 にする
        var data = new AudioClipData(stereo, 48000);
        Assert.Equal(300, data.Frames);
        Assert.Equal(300 / 48000.0, data.DurationSeconds, 12);
        Assert.Equal(600, data.Samples.Length);
        Assert.Equal(2, data.Peaks.Length);
        Assert.Equal(0.6f, data.Peaks[0]);
        Assert.Equal(1f, data.Peaks[1]);
    }

    [Fact]
    public void 音声データ_範囲のピーク()
    {
        var stereo = new float[256 * 2 * 3];
        stereo[0] = 0.1f;
        stereo[256 * 2] = 0.5f;
        stereo[256 * 2 * 2] = 0.9f;
        var data = new AudioClipData(stereo, 48000);
        double block = 256 / 48000.0;

        // 1つ目だけ・2つ目まで・全部（範囲が外にはみ出しても端で止める）
        Assert.Equal(0.1f, data.PeakBetween(0, block));
        Assert.Equal(0.5f, data.PeakBetween(0, block * 1.5));
        Assert.Equal(0.9f, data.PeakBetween(-1, 100));

        // 終わりが始め以下・ピークがない
        Assert.Equal(0f, data.PeakBetween(block, block));
        Assert.Equal(0f, data.PeakBetween(block, 0));
        Assert.Equal(0f, new AudioClipData(Array.Empty<float>(), 48000).PeakBetween(0, 1));
    }

    [Fact]
    public void 音声データ_同じ周波数で整数の位置はそのまま足す()
    {
        AudioClipData data = Data(1, -1, 2, -2, 3, -3);
        var output = new float[] { 10, 10, 10, 10, 10, 10, 10, 10 };

        // 先頭が1フレーム手前（負の位置は飛ばす）→ 2フレーム目からデータ、4フレーム目でデータが尽きる
        data.MixInto(output, -1 / 48000.0, 48000);
        Assert.Equal(new float[] { 10, 10, 11, 9, 12, 8, 13, 7 }, output);

        // 途中から（1フレーム目から）
        var tail = new float[4];
        data.MixInto(tail, 1 / 48000.0, 48000);
        Assert.Equal(new float[] { 2, -2, 3, -3 }, tail);
    }

    [Fact]
    public void 音声データ_周波数が違うと直線で補う()
    {
        // データは 24kHz、出力は 48kHz → 出力1フレームでデータ半フレーム進む
        var data = new AudioClipData(new float[] { 0, 0, 1, -1 }, 24000);
        var output = new float[10];
        data.MixInto(output, -1 / 48000.0, 48000);

        // 1フレーム目は負の位置で飛ばす。以降 0, 0.5, 1, 1.5（次のフレームがないので最後の値）
        Assert.Equal(new float[] { 0, 0, 0, 0, 0.5f, -0.5f, 1, -1, 1, -1 }, output);

        // データが尽きたら止める
        var longer = new float[14];
        data.MixInto(longer, 0, 48000);
        Assert.Equal(new float[] { 0, 0, 0.5f, -0.5f, 1, -1, 1, -1, 0, 0, 0, 0, 0, 0 }, longer);
    }

    [Fact]
    public void 音声データ_位置が半端なら直線で補う_最後のフレームは次がない()
    {
        AudioClipData data = Data(0, 0, 2, -2);
        var output = new float[4];
        data.MixInto(output, 0.5 / 48000.0, 48000);

        // 0.5 → 0と2の中間 1、1.5 → 次のフレームがないので最後の値 2
        Assert.Equal(new float[] { 1, -1, 2, -2 }, output);
    }

    [Fact]
    public void 音声データ_何もしない場合()
    {
        AudioClipData data = Data(1, 1);
        var empty = Array.Empty<float>();
        data.MixInto(empty, 0, 48000);

        var output = new float[2];
        data.MixInto(output, 0, 0);
        new AudioClipData(Array.Empty<float>(), 48000).MixInto(output, 0, 48000);
        Assert.Equal(new float[2], output);
    }

    // ───────── AudioClipLibrary ─────────

    [Fact]
    public void 読み込み_作成の引数()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AudioClipLibrary(sampleRate: 0));
        var lib = new AudioClipLibrary();
        Assert.IsType<WavAudioClipDecoder>(lib.Decoder);
        Assert.Equal(48000, lib.SampleRate);
        Assert.Contains("*.wav", lib.Decoder.DialogFilter, StringComparison.Ordinal);
        var decoder = new WavAudioClipDecoder();
        Assert.Same(decoder, new AudioClipLibrary(decoder, 44100).Decoder);
    }

    [Fact]
    public void 読み込み_ファイルの指定がない_見つからない()
    {
        var lib = new AudioClipLibrary();
        Assert.Null(lib.Get(null));
        Assert.Equal("ファイルが指定されていません。", lib.LastError);
        Assert.Null(lib.Get("  "));
        Assert.Null(lib.Get(_dir.File("none.wav")));
        Assert.Contains("見つかりません", lib.LastError, StringComparison.Ordinal);
        Assert.Equal(0, lib.CachedCount);
    }

    [Fact]
    public void 読み込み_ステレオ48k_同じファイルは使い回す_更新したら読み直す()
    {
        string path = AudioTrackTestData.WriteWav(_dir.File("a.wav"), 0.5);
        var lib = new AudioClipLibrary();
        AudioClipData? first = lib.Get(path);
        Assert.NotNull(first);
        Assert.Null(lib.LastError);
        Assert.Equal(24000, first.Frames);
        Assert.Equal(0.5f, first.Samples[0]);
        Assert.Equal(-0.5f, first.Samples[1]);
        Assert.Same(first, lib.Get(path));
        Assert.Equal(1, lib.CachedCount);

        AudioTrackTestData.WriteWav(path, 0.25);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        AudioClipData? second = lib.Get(path);
        Assert.NotSame(first, second);
        Assert.Equal(12000, second!.Frames);

        lib.Clear();
        Assert.Equal(0, lib.CachedCount);
    }

    [Fact]
    public void 読み込み_モノラル44k_ステレオ48kにする()
    {
        string path = AudioTrackTestData.WriteWav(_dir.File("m.wav"), 1, sampleRate: 44100, channels: 1, value: 0.4f);
        AudioClipData data = new AudioClipLibrary().Get(path)!;
        Assert.Equal(48000, data.SampleRate);
        Assert.InRange(data.Frames, 47000, 48000);
        Assert.Equal(1, data.DurationSeconds, 1);

        // 中ほどは左右とも同じ値
        int mid = data.Frames / 2;
        Assert.Equal(0.4f, data.Samples[mid * 2], 2);
        Assert.Equal(data.Samples[mid * 2], data.Samples[(mid * 2) + 1]);
    }

    [Fact]
    public void 読み込み_壊れたファイルは理由を残してnull()
    {
        string path = _dir.File("broken.wav");
        File.WriteAllText(path, "これは WAV ではない");
        var lib = new AudioClipLibrary();
        Assert.Null(lib.Get(path));
        Assert.Contains("読めません", lib.LastError, StringComparison.Ordinal);
        Assert.Contains("broken.wav", lib.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public void 読み込み_3チャンネル以上と0チャンネルは対応しない()
    {
        Assert.Throws<ArgumentNullException>(() => AudioClipLibrary.ReadAll(null!, 48000));
        Assert.Throws<NotSupportedException>(() => AudioClipLibrary.ReadAll(new AudioTrackTestData.FakeProvider(48000, 3, Array.Empty<int>()), 48000));
        Assert.Throws<NotSupportedException>(() => AudioClipLibrary.ReadAll(new AudioTrackTestData.FakeProvider(48000, 0, Array.Empty<int>()), 48000));
    }

    [Fact]
    public void 読み込み_奇数個で終わったら最後の1つを捨てる()
    {
        AudioClipData data = AudioClipLibrary.ReadAll(new AudioTrackTestData.FakeProvider(48000, 2, new[] { 4, 3 }), 48000);
        Assert.Equal(3, data.Frames);
    }

    [Fact]
    public void 読み込み_上限より長い分は読まない()
    {
        // 10Hz なら上限 20分 = 12000フレーム = 24000サンプル
        AudioClipData data = AudioClipLibrary.ReadAll(new AudioTrackTestData.FakeProvider(10, 2, Array.Empty<int>(), endless: true), 10);
        Assert.Equal((int)(AudioClipLibrary.MaxSeconds * 10), data.Frames);
    }

    // ───────── SilentSynthesizer ─────────

    [Fact]
    public void 音を出さない楽器_何をしても無音()
    {
        using var synth = new SilentSynthesizer();
        synth.NoteOn(60, 1);
        synth.NoteOff(60);
        synth.AllNotesOff();
        synth.SetPitchBend(1);
        synth.SetControl(7, 1);
        synth.LoadPreset("ピアノ");
        var buffer = new float[] { 1, 2, 3, 4 };
        Assert.Equal(4, synth.Read(buffer));
        Assert.Equal(new float[4], buffer);
        Assert.Equal(SilentSynthesizer.Label, synth.PresetName);
        Assert.Equal(new[] { SilentSynthesizer.Label }, synth.PresetNames);
        Assert.Equal(2, synth.WaveFormat.Channels);
    }

    [Fact]
    public void 楽器の作成元_音声トラックは音を出さない楽器()
    {
        var audio = new SequencerTrack { Kind = TrackKind.Audio, InstrumentPreset = "ピアノ" };
        var factory = new SequencerInstrumentFactory(new FakeSynthFactory(), new DrumLibrary(_dir.Path, _dir.Path, new FakeLogger()));
        Assert.IsType<SilentSynthesizer>(factory.CreateFor(audio));
        Assert.IsType<SilentSynthesizer>(SequencerInstrumentFactory.CreateFor(factory, audio));
        Assert.IsType<SilentSynthesizer>(SequencerInstrumentFactory.CreateFor(new FakeSynthFactory(), audio));
        Assert.IsType<FakeSynth>(SequencerInstrumentFactory.CreateFor(new FakeSynthFactory(), new SequencerTrack()));
    }

    // ───────── モデル ─────────

    [Fact]
    public void モデル_クリップの作成と複製()
    {
        var clip = new AudioClipRegion("C:/x/drums.wav", 960, 2.5);
        Assert.Equal("drums", clip.Name);
        Assert.Equal("C:/x/drums.wav", clip.FilePath);
        var named = new AudioClipRegion("b.wav", 0, 1, "ベース");
        Assert.Equal("ベース", named.Name);
        AudioClipRegion copy = clip.Clone();
        Assert.NotSame(clip, copy);
        Assert.Equal((clip.FilePath, clip.Name, clip.StartTick, clip.DurationSeconds), (copy.FilePath, copy.Name, copy.StartTick, copy.DurationSeconds));
        Assert.Equal("", new AudioClipRegion().FilePath);
    }

    [Fact]
    public void モデル_終わりの位置はテンポで変わる_ノートと比べて遅い方()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        var audio = new SequencerTrack { Kind = TrackKind.Audio };
        audio.Clips.Add(new AudioClipRegion("a.wav", 480, 1.0));
        p.Tracks.Add(audio);
        Assert.True(audio.IsAudio);
        Assert.False(p.Tracks[0].IsAudio);

        // テンポ120：1秒 = 960 ティック → 480 + 960
        Assert.Equal(1440, p.EndTick);
        p.Tempo = 60;
        Assert.Equal(480 + 480, p.ClipEndTick(audio.Clips[0]));

        // 範囲外のテンポは丸め、負の長さは 0、半端は切り上げ
        p.Tempo = 1000;
        Assert.Equal(1 * SequencerProject.MaxTempo / 60 * 480, p.SecondsToTicks(0, 1), 9);
        audio.Clips[0].DurationSeconds = -1;
        Assert.Equal(480, p.ClipEndTick(audio.Clips[0]));
        p.Tempo = 120;
        audio.Clips[0].DurationSeconds = 0.0001;
        Assert.Equal(481, p.ClipEndTick(audio.Clips[0]));
        Assert.Throws<ArgumentNullException>(() => p.ClipEndTick(null!));

        // ノートのほうが後ろ
        p.Tracks[0].Notes.Add(new NoteEvent(9600, 10, 60, 100));
        Assert.Equal(9610, p.EndTick);
    }

    // ───────── 保存・読み込み ─────────

    [Fact]
    public void 保存_音声トラックを保存して読み戻す_版は2()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        var audio = new SequencerTrack { Name = "ドラム（分離）", Kind = TrackKind.Audio };
        audio.Clips.Add(new AudioClipRegion(@"C:\stems\drums.wav", 1920, 3.25, "drums"));
        p.Tracks.Add(audio);
        string json = ProjectSerializer.Serialize(p);
        Assert.Contains("\"version\": 2", json, StringComparison.Ordinal);
        Assert.DoesNotContain("isAudio", json, StringComparison.Ordinal);

        SequencerProject back = ProjectSerializer.Deserialize(json);
        SequencerTrack t = back.Tracks[1];
        Assert.Equal(TrackKind.Audio, t.Kind);
        AudioClipRegion clip = Assert.Single(t.Clips);
        Assert.Equal((@"C:\stems\drums.wav", "drums", 1920L, 3.25), (clip.FilePath, clip.Name, clip.StartTick, clip.DurationSeconds));
        Assert.Equal(TrackKind.Midi, back.Tracks[0].Kind);
    }

    [Fact]
    public void 保存_版1のファイルはMIDIトラックとして読める()
    {
        const string json = """
        { "version": 1, "tempo": 100, "tracks": [ { "name": "旧", "notes": [ { "startTick": 0, "lengthTicks": 480, "note": 60, "velocity": 100 } ] } ] }
        """;
        SequencerProject p = ProjectSerializer.Deserialize(json);
        Assert.Equal(SequencerProject.VersionWithoutTimeChanges, p.Version);
        Assert.Equal(TrackKind.Midi, p.Tracks[0].Kind);
        Assert.Empty(p.Tracks[0].Clips);
        Assert.Single(p.Tracks[0].Notes);
    }

    [Fact]
    public void 保存_種類とクリップの範囲外の値を直す()
    {
        const string json = """
        { "version": 2, "tracks": [
          { "name": "音声", "kind": 1, "isDrum": true, "stepNote": 36, "instrumentPreset": "ピアノ",
            "notes": [ { "startTick": 0, "lengthTicks": 480, "note": 60, "velocity": 100 } ],
            "clips": [
              null,
              { "filePath": "", "startTick": 0, "durationSeconds": 1 },
              { "filePath": "  ", "startTick": 0, "durationSeconds": 1 },
              { "filePath": "neg.wav", "startTick": -1, "durationSeconds": 1 },
              { "filePath": "C:/a/ok.wav", "name": null, "startTick": 0, "durationSeconds": -3 },
              { "filePath": "b.wav", "name": "名前", "startTick": 10, "durationSeconds": 2 }
            ] },
          { "name": "種類が変", "kind": 9, "clips": [ { "filePath": "x.wav", "startTick": 0, "durationSeconds": 1 } ] },
          { "name": "クリップなし", "kind": 1, "clips": null }
        ] }
        """;
        SequencerProject p = ProjectSerializer.Deserialize(json);
        SequencerTrack audio = p.Tracks[0];
        Assert.True(audio.IsAudio);
        Assert.Equal(2, audio.Clips.Count);
        Assert.Equal("ok", audio.Clips[0].Name);
        Assert.Equal(0, audio.Clips[0].DurationSeconds);
        Assert.Equal("名前", audio.Clips[1].Name);
        Assert.Equal(2, audio.Clips[1].DurationSeconds);

        // 音声トラックはノート・楽器の設定を持たない
        Assert.Empty(audio.Notes);
        Assert.False(audio.IsDrum);
        Assert.Null(audio.StepNote);
        Assert.Null(audio.InstrumentPreset);

        // 知らない種類は MIDI にして、クリップは捨てる
        Assert.Equal(TrackKind.Midi, p.Tracks[1].Kind);
        Assert.Empty(p.Tracks[1].Clips);
        Assert.Empty(p.Tracks[2].Clips);
        Assert.True(p.Tracks[2].IsAudio);
    }

    [Fact]
    public void 保存_長さが数でないときは0にする()
    {
        var track = new SequencerTrack { Kind = TrackKind.Audio };
        track.Clips.Add(new AudioClipRegion("a.wav", 0, double.NaN));
        track.Clips.Add(new AudioClipRegion("b.wav", 0, double.PositiveInfinity));
        track.Clips.Add(new AudioClipRegion("c.wav", 0, 1.5));
        track.Accompaniment = new AccompanimentSettings();
        track.InstrumentPlugin = new MusicSoftware.Audio.Plugins.Vst3PluginReference();
        ProjectSerializer.NormalizeClips(track);
        Assert.Equal(new[] { 0, 0, 1.5 }, track.Clips.Select(c => c.DurationSeconds));
        Assert.Null(track.Accompaniment);
        Assert.Null(track.InstrumentPlugin);
    }

    // ───────── 再生データ・再生 ─────────

    private static SequencerProject AudioSong(long clipStart, out SequencerTrack audio, double seconds = 0.1)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        audio = new SequencerTrack { Name = "音声", Kind = TrackKind.Audio, Volume = 1f };
        audio.Clips.Add(new AudioClipRegion("a.wav", clipStart, seconds));
        p.Tracks[0] = audio;
        return p;
    }

    [Fact]
    public void 再生データ_クリップは読めたものだけ位置の順()
    {
        SequencerProject p = AudioSong(960, out SequencerTrack audio);
        audio.Clips.Add(new AudioClipRegion("b.wav", 0, 0.1));
        audio.Clips.Add(new AudioClipRegion("missing.wav", 0, 0.1));
        AudioClipData a = Data(1, 1);
        AudioClipData b = Data(2, 2);
        AudioClipData? Get(string path) => path switch { "a.wav" => a, "b.wav" => b, _ => null };

        PlaybackSnapshot s = PlaybackSnapshot.Build(p, new ISynthesizer[] { new SilentSynthesizer() }, clipData: Get);
        Assert.Equal(new long[] { 0, 960 }, s.Tracks[0].Clips.Select(c => c.StartTick));
        Assert.Same(b, s.Tracks[0].Clips[0].Data);

        // 読み込み手段がなければ鳴らさない
        Assert.Empty(PlaybackSnapshot.Build(p, new ISynthesizer[] { new SilentSynthesizer() }).Tracks[0].Clips);

        // MIDI トラックはクリップを見ない
        audio.Kind = TrackKind.Midi;
        Assert.Empty(PlaybackSnapshot.Build(p, new ISynthesizer[] { new FakeSynth() }, clipData: Get).Tracks[0].Clips);
    }

    private static (SequencePlayer Player, SequencerProject Project) AudioPlayer(long clipStart, AudioClipData data, bool mute = false, double seconds = 0.1)
    {
        SequencerProject p = AudioSong(clipStart, out SequencerTrack audio, seconds);
        audio.Mute = mute;
        var player = new SequencePlayer(new TransportClock());
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { new SilentSynthesizer() }, clipData: _ => data));
        return (player, p);
    }

    private static AudioClipData Constant(int frames, float value)
    {
        var stereo = new float[frames * 2];
        Array.Fill(stereo, value);
        return new AudioClipData(stereo, 48000);
    }

    [Fact]
    public void 再生_置いた位置から鳴り_長さが尽きたら無音()
    {
        // 480ティック＝0.5秒＝24000フレーム目から 100フレームだけ鳴る
        (SequencePlayer player, _) = AudioPlayer(480, Constant(100, 0.5f));
        player.Start(0);
        var buf = new float[24200 * 2];
        player.Read(buf);
        Assert.All(buf[..(23990 * 2)], v => Assert.Equal(0f, v));
        Assert.Equal(0.5f, buf[24010 * 2], 3);
        Assert.Equal(0.5f, buf[(24090 * 2) + 1], 3);
        Assert.All(buf[(24110 * 2)..], v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 再生_途中から再生すると途中の音から鳴る()
    {
        var stereo = new float[48000 * 2];
        for (int f = 0; f < 48000; f++)
        {
            stereo[f * 2] = f / 48000f;
        }

        (SequencePlayer player, _) = AudioPlayer(0, new AudioClipData(stereo, 48000), seconds: 1);
        player.Start(480); // 0.5秒の位置
        var buf = new float[4];
        player.Read(buf);
        Assert.Equal(0.5f, buf[0], 3);
    }

    [Fact]
    public void 再生_止まっている間とミュートは無音()
    {
        (SequencePlayer stopped, _) = AudioPlayer(0, Constant(1000, 0.5f));
        var buf = new float[200];
        stopped.Read(buf);
        Assert.All(buf, v => Assert.Equal(0f, v));

        (SequencePlayer muted, _) = AudioPlayer(0, Constant(1000, 0.5f), mute: true);
        muted.Start(0);
        muted.Read(buf);
        Assert.All(buf, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 再生_クリップより前_後の区間は何もしない()
    {
        // クリップの後ろから再生（offset が長さ以上）
        (SequencePlayer after, _) = AudioPlayer(0, Constant(100, 0.5f));
        after.Start(960);
        var buf = new float[200];
        after.Read(buf);
        Assert.All(buf, v => Assert.Equal(0f, v));

        // クリップが区間よりずっと後ろ（offset + 区間の長さ ≦ 0）
        (SequencePlayer before, _) = AudioPlayer(9600, Constant(100, 0.5f));
        before.Start(0);
        before.Read(buf);
        Assert.All(buf, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 再生_ループで戻るとクリップも頭から()
    {
        (SequencePlayer player, SequencerProject p) = AudioPlayer(0, Constant(48000, 0.5f));
        p.Loop = new LoopRange { Enabled = true, StartTick = 0, EndTick = 240 };
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { new SilentSynthesizer() }, clipData: _ => Constant(48000, 0.5f)));
        player.Start(0);
        var buf = new float[(12000 + 100) * 2];
        player.Read(buf);
        Assert.True(player.PositionTick < 240);
        Assert.Equal(0.5f, buf[^2], 3);
    }

    // ───────── 書き出し・MIDI ─────────

    [Fact]
    public void 書き出し_ステム対象に音声トラックを含め_クリップの音が入る()
    {
        string wav = AudioTrackTestData.WriteWav(_dir.File("stem.wav"), 0.5, value: 0.5f);
        SequencerProject p = SequencerProject.CreateDefault();
        var audio = new SequencerTrack { Name = "ドラム", Kind = TrackKind.Audio, Volume = 1f };
        audio.Clips.Add(new AudioClipRegion(wav, 0, 0.5));
        p.Tracks.Add(audio);
        p.Tracks.Add(new SequencerTrack { Kind = TrackKind.Audio }); // クリップなしは対象外
        Assert.Equal(new[] { 1 }, AudioExporter.StemTracks(p));

        var exporter = new AudioExporter(new SineSynthFactory(), new FakeMp3Encoder()) { TempFolder = _dir.Path };
        string output = _dir.File("mix.wav");
        MixExportResult result = exporter.ExportMix(p, output, new ExportOptions(AudioFormat.Wav32Float, 256, false, ExportScope.Mix, null), null, CancellationToken.None);

        // 長さは 0.5秒＋余韻2秒
        Assert.Equal(48000 * 5 / 2, result.Frames);
        using var reader = new WaveFileReader(output);
        var data = new float[4];
        reader.ToSampleProvider().Read(data);
        Assert.Equal(0.5f, data[2], 3);
        Assert.Equal(-0.5f, data[3], 3);

        IReadOnlyList<string> stems = exporter.ExportStems(p, _dir.Path, "曲", new ExportOptions(AudioFormat.Wav16, 256, false, ExportScope.Stems, null), null, CancellationToken.None);
        Assert.EndsWith("曲_02_ドラム.wav", Assert.Single(stems), StringComparison.Ordinal);
    }

    [Fact]
    public void MIDI書き出し_音声トラックは書かない()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        var audio = new SequencerTrack { Name = "音声", Kind = TrackKind.Audio };
        audio.Clips.Add(new AudioClipRegion("a.wav", 0, 1));
        p.Tracks.Insert(0, audio);
        using var ms = new MemoryStream();
        MidiFileConverter.Export(p, ms);
        MidiImportResult back = MidiFileConverter.Import(new MemoryStream(ms.ToArray()));
        SequencerTrack only = Assert.Single(back.Project.Tracks);
        Assert.Single(only.Notes);
    }
}
