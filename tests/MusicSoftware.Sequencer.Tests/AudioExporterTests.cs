using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>AudioExporter（形式・ステム・ディザ・マスタリング補助つきの書き出し）のテスト。</summary>
public sealed class AudioExporterTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeMp3Encoder _mp3 = new();

    public void Dispose() => _dir.Dispose();

    private static ExportOptions Options(AudioFormat format = AudioFormat.Wav16, bool dither = true, ExportScope scope = ExportScope.Mix, MasteringOptions? mastering = null) =>
        new(format, 256, dither, scope, mastering);

    private AudioExporter Exporter(ISynthesizerFactory? factory = null) =>
        new(factory ?? new SineSynthFactory(), _mp3) { DitherSeed = 1, TempFolder = _dir.Path };

    /// <summary>2秒の A4 が1トラック。</summary>
    private static SequencerProject Song(int tracks = 1)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 1f;
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480 * 4, 69, 100));
        for (int i = 1; i < tracks; i++)
        {
            p.Tracks.Add(new SequencerTrack { Name = $"T{i + 1}", Volume = 1f });
        }

        return p;
    }

    private static float[] ReadAll(string path)
    {
        using var reader = new WaveFileReader(path);
        var data = new float[reader.SampleCount * reader.WaveFormat.Channels];
        reader.ToSampleProvider().Read(data.AsSpan());
        return data;
    }

    private string[] LeftoverFiles() => Directory.GetFiles(_dir.Path).Where(f => f.Contains(".tmp", StringComparison.Ordinal) || Path.GetFileName(f).StartsWith("msseq_", StringComparison.Ordinal)).ToArray();

    [Fact]
    public void 作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new AudioExporter(null!, _mp3));
        Assert.Throws<ArgumentNullException>(() => new AudioExporter(new SineSynthFactory(), null!));
        Assert.Equal(48000, AudioExporter.SampleRate);
    }

    [Fact]
    public void 引数のnullは例外()
    {
        AudioExporter e = Exporter();
        string path = _dir.File("a.wav");
        Assert.Throws<ArgumentNullException>(() => e.ExportMix(null!, path, Options(), null, default));
        Assert.Throws<ArgumentNullException>(() => e.ExportMix(Song(), null!, Options(), null, default));
        Assert.Throws<ArgumentNullException>(() => e.ExportMix(Song(), path, null!, null, default));
        Assert.Throws<ArgumentNullException>(() => e.ExportStems(null!, _dir.Path, "a", Options(), null, default));
        Assert.Throws<ArgumentNullException>(() => e.ExportStems(Song(), null!, "a", Options(), null, default));
        Assert.Throws<ArgumentNullException>(() => e.ExportStems(Song(), _dir.Path, null!, Options(), null, default));
        Assert.Throws<ArgumentNullException>(() => e.ExportStems(Song(), _dir.Path, "a", null!, null, default));
        Assert.Throws<ArgumentNullException>(() => AudioExporter.StemTracks(null!));
    }

    [Fact]
    public void ステムの対象_ノートのあるトラックだけ()
    {
        SequencerProject p = Song(3);
        p.Tracks[2].Notes.Add(new NoteEvent(0, 10, 60, 100));
        Assert.Equal(new[] { 0, 2 }, AudioExporter.StemTracks(p));
    }

    [Fact]
    public void ステムのファイル名_使えない文字は置き換える()
    {
        Assert.Equal("曲_01_ピアノ.wav", AudioExporter.StemFileName("曲", 0, "ピアノ", AudioFormat.Wav24));
        Assert.Equal("曲_12_a_b_c_d_.aiff", AudioExporter.StemFileName("曲", 11, "a/b:c*d?", AudioFormat.Aiff16));
        Assert.Equal("x_03_t_.mp3", AudioExporter.StemFileName("x", 2, "t\u0001 ", AudioFormat.Mp3));
    }

    [Theory]
    [InlineData(AudioFormat.Wav16, 16)]
    [InlineData(AudioFormat.Wav24, 24)]
    [InlineData(AudioFormat.Wav32Float, 32)]
    public void ミックス_WAV_マスタリングなし(AudioFormat format, int bits)
    {
        string path = _dir.File("a.wav");
        var progress = new ListProgress();
        MixExportResult r = Exporter().ExportMix(Song(), path, Options(format), progress, default);
        Assert.Equal(path, r.Path);
        Assert.Equal(96000 + 96000, r.Frames);
        Assert.Null(r.Plan);
        Assert.Null(r.After);
        // 振幅 0.1 × 強さ 100/127 のサイン波 ≒ -22.1dB ⇒ およそ -21 LUFS
        Assert.InRange(r.Before.IntegratedLufs, -22, -20);
        using (var reader = new WaveFileReader(path))
        {
            Assert.Equal(bits, reader.WaveFormat.BitsPerSample);
            Assert.Equal(192000, reader.SampleCount);
        }

        Assert.Equal(1, progress.Values[^1]);
        Assert.Empty(LeftoverFiles());
    }

    [Fact]
    public void ミックス_AIFF()
    {
        string path = _dir.File("a.aiff");
        Exporter().ExportMix(Song(), path, Options(AudioFormat.Aiff24), null, default);
        using var reader = new AiffFileReader(path);
        Assert.Equal(24, reader.WaveFormat.BitsPerSample);
        Assert.Equal(192000 * 6, reader.Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ミックス_MP3は16bitのWAVを変換_作業用ファイルは消す(bool dither)
    {
        string path = _dir.File("a.mp3");
        Exporter().ExportMix(Song(), path, Options(AudioFormat.Mp3, dither), null, default);
        Assert.True(File.Exists(path));
        (string wav, string mp3, int bitrate, int bits) = Assert.Single(_mp3.Calls);
        Assert.Equal(path + ".tmp.mp3", mp3);
        Assert.Equal(".mp3", Path.GetExtension(mp3));
        Assert.Equal(256, bitrate);
        Assert.Equal(16, bits);
        Assert.False(File.Exists(wav));
        Assert.Empty(LeftoverFiles());
    }

    [Theory]
    [InlineData("曲.mp3", "曲.mp3.tmp.mp3")]
    [InlineData("曲.wav", "曲.wav.tmp.wav")]
    [InlineData("曲.aiff", "曲.aiff.tmp.aiff")]
    public void 作業用のファイル名は本来の拡張子で終わる(string path, string expected)
    {
        // Media Foundation は拡張子で MP3 かどうかを決めるため、.tmp で終わると変換に失敗する
        Assert.Equal(expected, AudioExporter.TempPathFor(path));
        Assert.Equal(Path.GetExtension(path), Path.GetExtension(AudioExporter.TempPathFor(path)));
    }

    [Fact]
    public void ステム_MP3の変換先も本来の拡張子で終わる()
    {
        Exporter().ExportStems(Song(), _dir.Path, "曲", Options(AudioFormat.Mp3), null, default);
        Assert.Equal(".mp3", Path.GetExtension(Assert.Single(_mp3.Calls).Mp3));
        Assert.Empty(LeftoverFiles());
    }

    [Fact]
    public void ミックス_MP3が使えない環境は例外()
    {
        _mp3.IsAvailable = false;
        Assert.Throws<NotSupportedException>(() => Exporter().ExportMix(Song(), _dir.File("a.mp3"), Options(AudioFormat.Mp3), null, default));
        Assert.Throws<NotSupportedException>(() => Exporter().ExportStems(Song(), _dir.Path, "a", Options(AudioFormat.Mp3), null, default));
        Assert.Throws<NotSupportedException>(() => new UnsupportedMp3Encoder().Encode("a", "b", 1));
        Assert.False(new UnsupportedMp3Encoder().IsAvailable);
    }

    [Fact]
    public void ミックス_MP3の変換に失敗したら何も残さない()
    {
        _mp3.Fail = true;
        string path = _dir.File("a.mp3");
        Assert.Throws<IOException>(() => Exporter().ExportMix(Song(), path, Options(AudioFormat.Mp3), null, default));
        Assert.False(File.Exists(path));
        Assert.Empty(LeftoverFiles());
    }

    [Fact]
    public void ミックス_中止したら何も残さない()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        string path = _dir.File("a.wav");
        Assert.Throws<OperationCanceledException>(() => Exporter().ExportMix(Song(), path, Options(), null, cts.Token));
        Assert.Throws<OperationCanceledException>(() =>
            Exporter().ExportMix(Song(), path, Options(mastering: new MasteringOptions(MasteringCharacter.Balanced, 1, -14)), null, cts.Token));
        Assert.False(File.Exists(path));
        Assert.Empty(LeftoverFiles());
    }

    [Theory]
    [InlineData(-14.0, MasteringCharacter.Balanced)]
    [InlineData(-11.0, MasteringCharacter.Clear)]
    [InlineData(-9.0, MasteringCharacter.Punch)]
    public void マスタリング_目標の音量に近づける_ピークは上限以下_長さは同じ(double target, MasteringCharacter character)
    {
        string plain = _dir.File("plain.wav");
        string mastered = _dir.File("m.wav");
        long frames = Exporter().ExportMix(Song(), plain, Options(AudioFormat.Wav32Float), null, default).Frames;
        var progress = new ListProgress();
        MixExportResult r = Exporter().ExportMix(Song(), mastered, Options(AudioFormat.Wav32Float, mastering: new MasteringOptions(character, 1, target)), progress, default);

        Assert.Equal(frames, r.Frames);
        Assert.NotNull(r.Plan);
        Assert.NotNull(r.After);
        Assert.InRange(r.After!.IntegratedLufs, target - 1, target + 0.5);
        Assert.True(r.After.PeakDb <= -1 + 1e-4);
        Assert.True(r.MakeupGainDb > 0);
        float[] data = ReadAll(mastered);
        Assert.Equal(frames * 2, data.Length);
        Assert.All(data, v => Assert.True(Math.Abs(v) <= 0.8913 + 1e-4));
        Assert.Equal(1, progress.Values[^1], 6);
        Assert.Contains(progress.Values, v => v is > 0.5 and < 0.75);
        Assert.Empty(LeftoverFiles());

        // 頭の位置がずれていない（先読みの遅れを戻している）
        float[] before = ReadAll(plain);
        int firstBefore = Array.FindIndex(before, v => Math.Abs(v) > 1e-4);
        int firstAfter = Array.FindIndex(data, v => Math.Abs(v) > 1e-4);
        Assert.InRange(firstAfter - firstBefore, -2, 2);
    }

    [Fact]
    public void マスタリング_かかり具合0なら音はほぼ変わらない()
    {
        string plain = _dir.File("plain.wav");
        string mastered = _dir.File("m.wav");
        Exporter().ExportMix(Song(), plain, Options(AudioFormat.Wav32Float), null, default);
        MixExportResult r = Exporter().ExportMix(Song(), mastered, Options(AudioFormat.Wav32Float, mastering: new MasteringOptions(MasteringCharacter.Warm, 0, -9)), null, default);
        Assert.Equal(0, r.Plan!.LowShelfDb);
        Assert.InRange(r.MakeupGainDb, -0.05, 0.05);
        float[] a = ReadAll(plain);
        float[] b = ReadAll(mastered);
        Assert.Equal(a.Length, b.Length);
        Assert.InRange(a.Zip(b, (x, y) => Math.Abs(x - y)).Max(), 0, 0.01);
    }

    [Fact]
    public void マスタリング_無音の曲は何もしない()
    {
        string path = _dir.File("m.wav");
        MixExportResult r = Exporter().ExportMix(SequencerProject.CreateDefault(), path, Options(mastering: new MasteringOptions(MasteringCharacter.Balanced, 1, -14)), null, default);
        Assert.True(r.Before.IsSilent);
        Assert.True(r.After!.IsSilent);
        Assert.Equal(0, r.MakeupGainDb);
        Assert.Equal(96000, r.Frames);
    }

    [Fact]
    public void マスタリング_大きすぎる音はリミッターで抑える()
    {
        var loud = new SineSynthFactory { Level = 1.5f };
        string path = _dir.File("m.wav");
        MixExportResult r = Exporter(loud).ExportMix(Song(), path, Options(AudioFormat.Wav24, mastering: new MasteringOptions(MasteringCharacter.Punch, 1, -9)), null, default);
        Assert.True(r.LimiterReductionDb > 0 || r.MakeupGainDb < 0);
        Assert.True(r.After!.PeakDb <= -0.99);
    }

    [Fact]
    public void ステム_トラックごと_長さは曲全体_ミュートとソロは見ない()
    {
        SequencerProject p = Song(3);
        p.Tracks[0].Name = "メロディ";
        p.Tracks[0].Mute = true;
        p.Tracks[2].Name = "ベース";
        p.Tracks[2].Solo = true;
        p.Tracks[2].Notes.Add(new NoteEvent(480, 480, 45, 100));
        var progress = new ListProgress();
        IReadOnlyList<string> files = Exporter().ExportStems(p, _dir.Path, "曲", Options(AudioFormat.Wav16), progress, default);
        Assert.Equal(new[] { _dir.File("曲_01_メロディ.wav"), _dir.File("曲_03_ベース.wav") }, files);
        float[] melody = ReadAll(files[0]);
        float[] bass = ReadAll(files[1]);
        Assert.Equal(192000 * 2, melody.Length);
        Assert.Equal(melody.Length, bass.Length);

        // メロディは頭から鳴り、ベースは 1拍目（24000 フレーム）までは無音
        Assert.True(Math.Abs(melody[2001]) > 0.001);
        Assert.InRange(bass[..(24000 * 2)].Max(Math.Abs), 0, 0.0001);
        Assert.True(bass[(24000 * 2)..(30000 * 2)].Max(Math.Abs) > 0.01);
        Assert.Equal(1, progress.Values[^1]);
        Assert.Contains(0.5, progress.Values);

        // 元のプロジェクトは変えない
        Assert.True(p.Tracks[0].Mute);
        Assert.False(p.Tracks[0].Solo);
        Assert.Empty(LeftoverFiles());
    }

    [Fact]
    public void ステム_MP3()
    {
        IReadOnlyList<string> files = Exporter().ExportStems(Song(), _dir.Path, "曲", Options(AudioFormat.Mp3), null, default);
        Assert.Equal(_dir.File("曲_01_トラック 1.mp3"), Assert.Single(files));
        Assert.True(File.Exists(files[0]));
        Assert.Single(_mp3.Calls);
    }

    [Fact]
    public void ステム_途中で失敗したら書いた分も消す()
    {
        SequencerProject p = Song(2);
        p.Tracks[1].Notes.Add(new NoteEvent(0, 10, 60, 100));
        var factory = new FailingFactory(failAt: 3);
        Assert.Throws<InvalidOperationException>(() => Exporter(factory).ExportStems(p, _dir.Path, "曲", Options(), null, default));
        Assert.Empty(Directory.GetFiles(_dir.Path));
    }

    [Fact]
    public void ステム_対象がなければ何も書かない()
    {
        var progress = new ListProgress();
        Assert.Empty(Exporter().ExportStems(SequencerProject.CreateDefault(), _dir.Path, "曲", Options(), progress, default));
        Assert.Equal(new[] { 1.0 }, progress.Values);
        Assert.Empty(Exporter().ExportStems(SequencerProject.CreateDefault(), _dir.Path, "曲", Options(), null, default));
    }

    /// <summary>決まった回数目で例外を出す楽器の工場。</summary>
    private sealed class FailingFactory(int failAt) : ISynthesizerFactory
    {
        private int _count;

        public ISynthesizer Create(string? presetName = null) =>
            ++_count == failAt ? throw new InvalidOperationException("作れない") : new SineSynth();
    }
}
