using System.Collections.Concurrent;
using MusicSoftware.Core.Services;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Input;
using MusicSoftware.Synth.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Synth.Tests.Input;

/// <summary>
/// 直近のフレーズを覚える <see cref="PhraseCapture"/> と、WAV に録る <see cref="SynthAudioRecorder"/> のテスト（Issue #187）。
/// 複合条件の表はテスト仕様書（シンセ）の M-30～M-32。
/// </summary>
public sealed class PhraseAndRecorderTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private double _time;

    public PhraseAndRecorderTests()
    {
        Directory.CreateDirectory(_dir.Path);
    }

    public void Dispose() => _dir.Dispose();

    private PhraseCapture Create() => new(() => _time);

    // ---- PhraseCapture ----

    [Fact]
    public void フレーズ_何も弾いていなければ空()
    {
        PhraseCapture p = Create();
        Assert.False(p.HasPhrase);
        Assert.Equal(0, p.Count);
        Assert.Empty(p.ToNotes(120));
    }

    [Fact]
    public void フレーズ_時計を渡さなくても使える()
    {
        var p = new PhraseCapture();
        p.NoteOn(60, 1f);
        p.NoteOff(60);
        Assert.Single(p.ToNotes(120));
    }

    [Fact]
    public void フレーズ_最初の音を0拍目にして_テンポで拍に直す()
    {
        PhraseCapture p = Create();
        _time = 10;
        p.NoteOn(60, 1f);
        _time = 10.5;
        p.NoteOff(60);              // 0.5 秒 = 120 BPM で 1 拍
        _time = 11;
        p.NoteOn(64, 0.5f);         // 1 秒後 = 2 拍目
        p.NoteOn(67, 0f);           // 和音（強さ0は1にする）
        _time = 12;
        p.NoteOff(64);
        p.NoteOff(67);

        IReadOnlyList<ImportedNote> notes = p.ToNotes(120);
        Assert.Equal(
            new[]
            {
                new ImportedNote(0, 1, 60, 127),
                new ImportedNote(2, 2, 64, 64),
                new ImportedNote(2, 2, 67, 1),
            },
            notes);
        Assert.True(p.HasPhrase);
        Assert.Equal(3, p.Count);

        // 60 BPM なら拍は半分
        Assert.Equal(1, p.ToNotes(60)[1].StartBeat);
        Assert.Throws<ArgumentOutOfRangeException>(() => p.ToNotes(0));
    }

    [Fact]
    public void フレーズ_押したままの音は今の時刻で終わったことにし_短すぎる音は最小の長さにする()
    {
        PhraseCapture p = Create();
        p.NoteOn(60, 1f);
        p.NoteOff(60);              // 長さ 0
        _time = 1;
        p.NoteOn(62, 1f);           // 押したまま
        _time = 2;
        IReadOnlyList<ImportedNote> notes = p.ToNotes(60);
        Assert.Equal(PhraseCapture.MinLengthBeats, notes[0].LengthBeats);
        Assert.Equal(1, notes[1].LengthBeats);
    }

    // 新しいフレーズにする条件「押している鍵盤がない かつ 離してから4秒以上」（表 M-30）
    [Fact]
    public void フレーズ_鍵盤をすべて離して4秒以上あけて弾くと新しいフレーズになる()
    {
        PhraseCapture p = Create();
        p.NoteOn(60, 1f);
        p.NoteOff(60);

        _time = PhraseCapture.GapSeconds - 0.01;
        p.NoteOn(62, 1f);           // 真・偽：4秒たっていないので続き
        Assert.Equal(2, p.Count);

        _time += PhraseCapture.GapSeconds + 1;
        p.NoteOn(64, 1f);           // 偽・－：62 を押したままなので続き
        Assert.Equal(3, p.Count);
        p.NoteOff(62);
        p.NoteOff(64);

        _time += PhraseCapture.GapSeconds;
        p.NoteOn(65, 1f);           // 真・真：ちょうど4秒あけた → 前のフレーズを捨てる
        Assert.Equal(1, p.Count);
        Assert.Equal(65, p.ToNotes(120)[0].Note);
    }

    [Fact]
    public void フレーズ_鳴らしていない音を離しても何もしない_同じ音の2回目は新しい方から閉じる()
    {
        PhraseCapture p = Create();
        p.NoteOff(60);              // 何も鳴っていない
        p.NoteOn(60, 1f);
        _time = 1;
        p.NoteOn(60, 1f);
        _time = 2;
        p.NoteOff(60);              // 2つ目（新しい方）が閉じる
        p.NoteOff(61);              // 別の音
        _time = 3;
        IReadOnlyList<ImportedNote> notes = p.ToNotes(60);
        Assert.Equal(3, notes[0].LengthBeats);   // 1つ目は押したまま（今の時刻で終わり）
        Assert.Equal(1, notes[1].LengthBeats);
    }

    // 古い音を捨てる条件「終わっている かつ 5分より前に終わった」（表 M-31）
    [Fact]
    public void フレーズ_5分より前に終わった音は捨て_押したままの音は残す()
    {
        PhraseCapture p = Create();
        p.NoteOn(48, 1f);           // 押したまま（偽・－：終わっていない）
        p.NoteOn(60, 1f);
        p.NoteOff(60);
        _time = 1;
        p.NoteOn(62, 1f);
        p.NoteOff(62);              // 真・偽：5分たっていない

        _time = PhraseCapture.MaxSeconds + 0.5;
        p.NoteOn(64, 1f);           // 60 は 300.5 秒前に終わった（真・真）→ 捨てる
        IReadOnlyList<ImportedNote> notes = p.ToNotes(60);
        Assert.Equal(new[] { 48, 62, 64 }, notes.Select(n => n.Note));
    }

    [Fact]
    public void フレーズ_Clearで捨て_押していた数も戻す()
    {
        PhraseCapture p = Create();
        p.NoteOn(60, 1f);
        p.Clear();
        Assert.False(p.HasPhrase);
        p.NoteOff(60);              // 捨てた音を離しても何もしない
        _time = 1;
        p.NoteOn(62, 1f);           // 押している数は 0 に戻っているので、離した時刻なし → 新しいフレーズ
        Assert.Equal(1, p.Count);
    }

    // ---- SynthAudioRecorder ----

    private static float[] Tone(int frames, float value)
    {
        var b = new float[frames * 2];
        Array.Fill(b, value);
        return b;
    }

    private static float[] ReadWav(string path)
    {
        using var reader = new WaveFileReader(path);
        Assert.Equal(48000, reader.WaveFormat.SampleRate);
        Assert.Equal(2, reader.WaveFormat.Channels);
        Assert.Equal(WaveFormatEncoding.IeeeFloat, reader.WaveFormat.Encoding);
        ISampleProvider samples = reader.ToSampleProvider();
        var all = new List<float>();
        var buf = new float[4096];
        int n;
        while ((n = samples.Read(buf.AsSpan())) > 0)
        {
            all.AddRange(buf.Take(n));
        }

        return all.ToArray();
    }

    [Fact]
    public void 録音_鳴り始めから書き_止めると長さが分かる()
    {
        string path = Path.Combine(_dir.Path, "a.wav");
        using var r = new SynthAudioRecorder();
        Assert.False(r.IsRecording);
        Assert.Null(r.Stop());
        r.Write(Tone(10, 0.5f));    // 録音中でないので捨てる

        r.Start(path);
        Assert.True(r.IsRecording);
        r.Start(path);              // 録音中は何もしない
        r.Write(new float[200]);    // 鳴り始める前の無音は書かない
        var first = new float[8];
        first[5] = 0.25f;           // 右の3フレーム目から → 左右の組の頭（4番目）から書く
        r.Write(first);
        r.Write(Tone(48000, 0.1f));
        r.Write(new float[96]);     // 鳴り始めた後の無音は書く
        SynthRecording? rec = r.Stop();

        Assert.False(r.IsRecording);
        Assert.NotNull(rec);
        Assert.Equal(path, rec!.FilePath);
        Assert.Equal((4 + 96000 + 96) / 2.0 / 48000, rec.Seconds, 6);
        Assert.False(r.DroppedSamples);
        float[] samples = ReadWav(path);
        Assert.Equal(4 + 96000 + 96, samples.Length);
        Assert.Equal(0.25f, samples[1]);
        Assert.Equal(0.1f, samples[4]);
    }

    [Fact]
    public void 録音_音が入っていなければファイルを消す()
    {
        string path = Path.Combine(_dir.Path, "silent.wav");
        var r = new SynthAudioRecorder();
        r.Start(path);
        r.Write(new float[100]);
        SynthRecording? rec = r.Stop();
        Assert.Equal(new SynthRecording(null, 0), rec);
        Assert.False(File.Exists(path));
        Assert.Throws<ArgumentException>(() => r.Start(""));
    }

    [Fact]
    public void 録音_無音でなくなる位置()
    {
        Assert.Equal(-1, SynthAudioRecorder.FirstAudible(new float[4]));
        Assert.Equal(-1, SynthAudioRecorder.FirstAudible(ReadOnlySpan<float>.Empty));
        Assert.Equal(2, SynthAudioRecorder.FirstAudible(new[] { 0f, SynthAudioRecorder.SilenceThreshold / 2, -SynthAudioRecorder.SilenceThreshold }));
    }

    [Fact]
    public void 録音_書き込み待ちがいっぱいなら捨てて印を付け_止めた後に届いた分は黙って捨てる()
    {
        var full = new BlockingCollection<float[]>(1);
        Assert.True(SynthAudioRecorder.TryEnqueue(full, new float[2]));
        Assert.False(SynthAudioRecorder.TryEnqueue(full, new float[2]));
        full.CompleteAdding();
        Assert.True(SynthAudioRecorder.TryEnqueue(full, new float[2]));
    }

    [Fact]
    public void 録音_書き込みが追いつかないと捨てた印が付く()
    {
        var gate = new ManualResetEventSlim(false);
        string path = Path.Combine(_dir.Path, "slow.wav");
        SlowStream? stream = null;
        var r = new SynthAudioRecorder(p => stream = new SlowStream(new FileStream(p, FileMode.Create), gate));
        r.Start(path);
        stream!.Armed = true;
        for (int i = 0; i < SynthAudioRecorder.MaxQueuedChunks + 10; i++)
        {
            r.Write(Tone(1, 0.5f));
        }

        Assert.True(r.DroppedSamples);
        gate.Set();
        SynthRecording rec = r.Stop()!;
        Assert.NotNull(rec.FilePath);
    }

    [Fact]
    public void 録音_書き込みに失敗したら例外にしてファイルを消す()
    {
        string path = Path.Combine(_dir.Path, "broken.wav");
        FailingStream? stream = null;
        var r = new SynthAudioRecorder(p => stream = new FailingStream(new FileStream(p, FileMode.Create)));
        r.Start(path);
        stream!.Armed = true;
        r.Write(Tone(48000, 0.5f));  // 大きいので書き込みの途中で失敗する
        r.Write(Tone(48000, 0.5f));  // 失敗したあとの分は書かない
        var ex = Assert.Throws<IOException>(() => r.Stop());
        Assert.IsType<IOException>(ex.InnerException);
        Assert.Equal("ディスクがいっぱいです", ex.InnerException!.Message);
        Assert.False(File.Exists(path));
        Assert.False(r.IsRecording);
    }

    [Fact]
    public void 録音_閉じるときに失敗しても例外にし_消せなくても続ける()
    {
        string path = Path.Combine(_dir.Path, "close.wav");
        FailingStream? stream = null;
        var deleted = new List<string>();
        var r = new SynthAudioRecorder(
            p => stream = new FailingStream(new FileStream(p, FileMode.Create)),
            p =>
            {
                deleted.Add(p);
                throw new UnauthorizedAccessException("消せません");
            });
        r.Start(path);
        r.Write(Tone(10, 0.5f));     // 小さいので書き込みは通り、閉じるときの書き出しで失敗する
        Thread.Sleep(50);
        stream!.Armed = true;
        Assert.Throws<IOException>(() => r.Stop());
        Assert.Equal(new[] { path }, deleted);
        Assert.False(r.IsRecording);
    }

    [Fact]
    public void 録音_Disposeで止め_閉じるときの失敗は無視する()
    {
        string path = Path.Combine(_dir.Path, "d.wav");
        FailingStream? stream = null;
        var r = new SynthAudioRecorder(p => stream = new FailingStream(new FileStream(p, FileMode.Create)));
        r.Start(path);
        stream!.Armed = true;
        r.Write(Tone(10, 0.5f));
        r.Dispose();
        Assert.False(r.IsRecording);

        var ok = new SynthAudioRecorder();
        ok.Start(Path.Combine(_dir.Path, "e.wav"));
        ok.Write(Tone(10, 0.5f));
        ok.Dispose();
        Assert.True(File.Exists(Path.Combine(_dir.Path, "e.wav")));
    }

    [Fact]
    public void 音源_録る先をつなぐと出力の写しが届く()
    {
        var e = new SynthEngine();
        var tap = new ListTap();
        e.Tap = tap;
        Assert.Same(tap, e.Tap);
        e.SetPatch(new SynthPatch { AmpAttack = 0.001 });
        e.NoteOn(60, 1f);
        var buffer = new float[481];  // 奇数個：端数の1つは渡さない
        e.Read(buffer);
        Assert.Equal(480, tap.Samples.Count);
        Assert.Equal(buffer.Take(480), tap.Samples);
        e.Tap = null;
        e.Read(buffer);
        Assert.Equal(480, tap.Samples.Count);
    }

    private sealed class ListTap : ISampleTap
    {
        public List<float> Samples { get; } = new();

        public void Write(ReadOnlySpan<float> samples) => Samples.AddRange(samples.ToArray());
    }

    /// <summary>Armed にしたあとの書き込みで失敗するストリーム（ヘッダーは書ける）。</summary>
    private sealed class FailingStream(Stream inner) : Stream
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
                throw new IOException("ディスクがいっぱいです");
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
                throw new IOException("ディスクがいっぱいです");
            }

            inner.Write(buffer, offset, count);
        }

        protected override void Dispose(bool disposing)
        {
            inner.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>合図があるまで書き込みを待たせるストリーム。</summary>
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
