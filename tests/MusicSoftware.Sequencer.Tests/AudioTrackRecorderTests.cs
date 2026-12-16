using MusicSoftware.Sequencer.Recording;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// AudioTrackRecorder（シーケンサーの音声トラックへの録音、Issue #115）のテスト。
/// 1フレーム＝1ティック（ticksPerFrame=1）、サンプリング周波数 1000Hz（1ms＝1フレーム）で数えやすくしている。
/// </summary>
public sealed class AudioTrackRecorderTests : IDisposable
{
    private const int Rate = 1000;
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private static float[] Ramp(int frames, int channels = 1, float from = 0.001f)
    {
        var a = new float[frames * channels];
        for (int i = 0; i < a.Length; i++)
        {
            a[i] = from * (i + 1);
        }

        return a;
    }

    private static float[] ReadAll(string path)
    {
        using var reader = new WaveFileReader(path);
        var provider = reader.ToSampleProvider();
        var all = new List<float>();
        var buf = new float[1024];
        int n;
        while ((n = provider.Read(buf.AsSpan())) > 0)
        {
            all.AddRange(buf.Take(n));
        }

        return all.ToArray();
    }

    private string Start(AudioTrackRecorder r, long startTick = 100, long? endTick = null, int latencyMs = 0, int channels = 1, double maxSeconds = 60)
    {
        string path = _dir.File($"rec_{Guid.NewGuid():N}.wav");
        r.Start(path, Rate, channels, startTick, endTick, 1.0, latencyMs, maxSeconds);
        return path;
    }

    [Fact]
    public void 開始前_停止中は何も書かず_停止はnull()
    {
        var r = new AudioTrackRecorder();
        Assert.False(r.IsRecording);
        r.Write(Ramp(10), 1000);
        Assert.Null(r.Stop());
        Assert.Equal(0, r.WrittenFrames);
    }

    [Fact]
    public void カウントイン中と開始位置ちょうどまでは捨て_越えた塊から開始位置の分だけ書く()
    {
        var r = new AudioTrackRecorder();
        string path = Start(r, startTick: 100);
        Assert.True(r.IsRecording);
        r.Write(Ramp(50), -500);   // カウントイン中（負の位置）
        r.Write(Ramp(50), 100);    // 塊の終わりがちょうど開始位置 → まだ前
        Assert.Equal(0, r.WrittenFrames);

        // 塊は 80～120 の 40 フレーム → 開始位置 100 から後ろの 20 フレームを書く
        float[] block = Ramp(40);
        r.Write(block, 120);
        Assert.Equal(20, r.WrittenFrames);
        r.Write(Ramp(10), 130);
        RecordedAudioTake take = r.Stop()!;
        Assert.False(r.IsRecording);
        Assert.Equal((path, 100L, 30L, Rate), (take.FilePath, take.StartTick, take.Frames, take.SampleRate));
        Assert.Equal(0.03, take.DurationSeconds, 9);
        float[] data = ReadAll(path);
        Assert.Equal(30, data.Length);
        Assert.Equal(block[20], data[0], 4);
        Assert.Equal(block[39], data[19], 4);
    }

    [Fact]
    public void 塊の始めが開始位置より後なら頭から全部書く()
    {
        // 再生位置の計算がずれて、塊の始め（150）が開始位置（100）より後に来た場合（offset は 0 に丸める）
        var r = new AudioTrackRecorder();
        Start(r, startTick: 100);
        r.Write(Ramp(10), 160);
        Assert.Equal(10, r.WrittenFrames);
        Assert.NotNull(r.Stop());
    }

    [Fact]
    public void 遅れの補正の分は最初の音を捨てて前へずらす_塊をまたいでも数える()
    {
        var r = new AudioTrackRecorder();
        string path = Start(r, startTick: 0, latencyMs: 15);   // 15 フレーム捨てる
        float[] a = Ramp(10);
        float[] b = Ramp(10, from: 0.01f);
        r.Write(a, 10);   // 全部捨てる（残り 5）
        Assert.Equal(0, r.WrittenFrames);
        r.Write(b, 20);   // 5 捨てて 5 書く
        Assert.Equal(5, r.WrittenFrames);
        r.Stop();
        float[] data = ReadAll(path);
        Assert.Equal(b[5], data[0], 4);
    }

    [Fact]
    public void 終わりの位置まで録ると一度だけ知らせて以降は書かない_遅れの補正の分だけ長く録る()
    {
        var r = new AudioTrackRecorder();
        int ended = 0;
        r.EndReached += (_, _) => ended++;
        Start(r, startTick: 0, endTick: 30, latencyMs: 5);   // 30 + 5 = 35 フレームで終わる
        r.Write(Ramp(20), 20);
        Assert.Equal(0, ended);
        r.Write(Ramp(20), 40);   // 15 フレームだけ使う
        Assert.Equal(1, ended);
        Assert.Equal(30, r.WrittenFrames);
        r.Write(Ramp(20), 60);   // 終わった後は無視
        Assert.Equal(1, ended);
        Assert.Equal(30, r.WrittenFrames);
        Assert.True(r.IsRecording);   // 止めるのは受け取った側
        Assert.Equal(30, r.Stop()!.Frames);
    }

    [Fact]
    public void 長さの上限で止まる()
    {
        var r = new AudioTrackRecorder();
        int ended = 0;
        r.EndReached += (_, _) => ended++;
        Start(r, startTick: 0, maxSeconds: 0.025);   // 25 フレーム
        r.Write(Ramp(20), 20);
        r.Write(Ramp(20), 40);
        Assert.Equal(1, ended);
        Assert.Equal(25, r.Stop()!.Frames);
    }

    [Fact]
    public void ステレオはチャンネル数ごとに数えて書く()
    {
        var r = new AudioTrackRecorder();
        string path = Start(r, startTick: 0, channels: 2);
        float[] block = Ramp(10, 2);
        r.Write(block, 10);
        Assert.Equal(10, r.WrittenFrames);
        r.Stop();
        using var reader = new WaveFileReader(path);
        Assert.Equal(2, reader.WaveFormat.Channels);
        Assert.Equal(24, reader.WaveFormat.BitsPerSample);
        Assert.Equal(Rate, reader.WaveFormat.SampleRate);
    }

    [Fact]
    public void 何も録れなかったらファイルを消してnull_消せなくても続ける()
    {
        var deleted = new List<string>();
        var r = new AudioTrackRecorder(_ => new MemoryStream(), p => deleted.Add(p));
        r.Start("a.wav", Rate, 1, 100, null, 1, 0, 60);
        r.Write(Ramp(10), 50);
        Assert.Null(r.Stop());
        Assert.Equal(new[] { "a.wav" }, deleted);

        var r2 = new AudioTrackRecorder(_ => new MemoryStream(), _ => throw new IOException("使用中"));
        r2.Start("b.wav", Rate, 1, 0, null, 1, 0, 60);
        Assert.Null(r2.Stop());

        var r3 = new AudioTrackRecorder(_ => new MemoryStream(), _ => throw new UnauthorizedAccessException());
        r3.Start("c.wav", Rate, 1, 0, null, 1, 0, 60);
        Assert.Null(r3.Stop());
    }

    [Fact]
    public void 書き込みに失敗したら以降は書かずにnullを返す()
    {
        var stream = new FailingStream();
        var deleted = new List<string>();
        var r = new AudioTrackRecorder(_ => stream, deleted.Add);
        r.Start("x.wav", Rate, 1, 0, null, 1, 0, 60);
        stream.Fail = true;
        r.Write(Ramp(10), 10);
        SpinWait.SpinUntil(() => r.Failure is not null, 5000);
        r.Write(Ramp(10), 20);   // 失敗の後は書かない
        Assert.Null(r.Stop());
        Assert.IsType<IOException>(r.Failure);
        Assert.Single(deleted);
    }

    [Fact]
    public void 入力のレベルは最大値を返して0に戻す_1を超えたら1()
    {
        var r = new AudioTrackRecorder(_ => new MemoryStream(), _ => { });
        Assert.Equal(0f, r.TakePeak());
        r.Start("a.wav", Rate, 1, 100, null, 1, 0, 60);
        r.Write(new[] { 0.1f, -0.5f, 0.2f }, -10);   // カウントイン中もレベルは測る
        Assert.Equal(0.5f, r.TakePeak());
        Assert.Equal(0f, r.TakePeak());
        r.Write(new[] { 1.5f }, -5);
        Assert.Equal(1f, r.TakePeak());
        r.Stop();
    }

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(0, 0)]
    [InlineData(10, 480)]
    [InlineData(500, 24000)]
    [InlineData(900, 24000)]
    public void 遅れの補正のフレーム数は0から500ミリ秒に丸める(int ms, long frames) =>
        Assert.Equal(frames, AudioTrackRecorder.LatencyFrames(ms, 48000));

    [Fact]
    public void 開始の引数を確かめる_録音中にもう一度始めると例外()
    {
        var r = new AudioTrackRecorder(_ => new MemoryStream(), _ => { });
        Assert.Throws<ArgumentException>(() => r.Start(" ", Rate, 1, 0, null, 1, 0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Start("a", 0, 1, 0, null, 1, 0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Start("a", Rate, 0, 0, null, 1, 0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Start("a", Rate, 1, 0, null, 0, 0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Start("a", Rate, 1, 0, null, double.NaN, 0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Start("a", Rate, 1, 0, null, double.PositiveInfinity, 0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Start("a", Rate, 1, 100, 100, 1, 0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Start("a", Rate, 1, 100, 50, 1, 0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Start("a", Rate, 1, 0, null, 1, 0, 0));
        Assert.Throws<ArgumentNullException>(() => new AudioTrackRecorder(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new AudioTrackRecorder(_ => new MemoryStream(), null!));
        Assert.False(r.IsRecording);

        r.Start("a", Rate, 1, 0, 10, 1, 0, 60);
        Assert.Throws<InvalidOperationException>(() => r.Start("b", Rate, 1, 0, null, 1, 0, 60));
        r.Dispose();
        Assert.False(r.IsRecording);
    }

    [Fact]
    public void ファイルを作れなければ例外で_録音中にならない()
    {
        var r = new AudioTrackRecorder(_ => throw new IOException("作れない"), _ => { });
        Assert.Throws<IOException>(() => r.Start("a", Rate, 1, 0, null, 1, 0, 60));
        Assert.False(r.IsRecording);

        // 書き込み用に開けないストリームは WAV の書き出しで例外になり、ストリームは閉じる
        var readOnly = new MemoryStream(new byte[10], writable: false);
        var r2 = new AudioTrackRecorder(_ => readOnly, _ => { });
        Assert.ThrowsAny<Exception>(() => r2.Start("a", Rate, 1, 0, null, 1, 0, 60));
        Assert.False(r2.IsRecording);
        Assert.False(readOnly.CanRead);
    }

    [Fact]
    public void 実際のファイルはフォルダを作って書く_同じ名前があれば例外()
    {
        var r = new AudioTrackRecorder();
        string path = Path.Combine(_dir.Path, "新しいフォルダ", "録音.wav");
        r.Start(path, Rate, 1, 0, null, 1, 0, 60);
        r.Write(Ramp(5), 5);
        Assert.NotNull(r.Stop());
        Assert.True(File.Exists(path));
        Assert.Throws<IOException>(() => r.Start(path, Rate, 1, 0, null, 1, 0, 60));

        // 何も録らなければ消す
        string empty = _dir.File("空.wav");
        r.Start(empty, Rate, 1, 0, null, 1, 0, 60);
        Assert.Null(r.Stop());
        Assert.False(File.Exists(empty));

        // フォルダの付かない名前（今のフォルダに作る）も受け付ける
        string cwd = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = _dir.Path;
            r.Start("相対.wav", Rate, 1, 0, null, 1, 0, 60);
            Assert.Null(r.Stop());
        }
        finally
        {
            Environment.CurrentDirectory = cwd;
        }
    }

    [Fact]
    public void 終わりに届いても受け取る相手がいなくてもよい()
    {
        var r = new AudioTrackRecorder(_ => new MemoryStream(), _ => { });
        r.Start("a.wav", Rate, 1, 0, 5, 1, 0, 60);
        r.Write(Ramp(10), 10);
        Assert.Equal(5, r.Stop()!.Frames);
    }

    [Fact]
    public void 最後にファイルを閉じるときだけ失敗しても失敗として扱う()
    {
        var stream = new FailingStream();
        var r = new AudioTrackRecorder(_ => stream, _ => { });
        r.Start("x.wav", Rate, 1, 0, null, 1, 0, 60);
        r.Write(Ramp(10), 10);
        SpinWait.SpinUntil(() => stream.Length > 44, 5000);
        stream.Fail = true;
        Assert.Null(r.Stop());
        Assert.IsType<IOException>(r.Failure);
    }

    [Fact]
    public void フォルダの名前が取れない場所には作れない()
    {
        string root = Path.GetPathRoot(Path.GetTempPath())!;
        var r = new AudioTrackRecorder();
        Assert.ThrowsAny<Exception>(() => r.Start(root, Rate, 1, 0, null, 1, 0, 60));
        Assert.False(r.IsRecording);
    }

    private sealed class FailingStream : MemoryStream
    {
        public bool Fail { get; set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Fail)
            {
                throw new IOException("ディスクがいっぱい");
            }

            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Fail)
            {
                throw new IOException("ディスクがいっぱい");
            }

            base.Write(buffer);
        }
    }
}
