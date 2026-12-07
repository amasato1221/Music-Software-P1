using MusicSoftware.Audio.Dsp;
using MusicSoftware.Recorder.Recording;

namespace MusicSoftware.Recorder.Tests;

/// <summary>RecordingFormat / ChannelMapper / RecordingSession / MonitorBuffer / LevelAccumulator のテスト。</summary>
public class RecordingTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeFileSystem _files = new();

    public void Dispose() => _temp.Dispose();

    // ── RecordingFormat ──

    [Theory]
    [InlineData(48000, 16, 2, true)]
    [InlineData(44100, 24, 1, true)]
    [InlineData(22050, 16, 2, false)]   // 周波数が選べない値
    [InlineData(48000, 8, 2, false)]    // ビット数が選べない値
    [InlineData(48000, 16, 6, false)]   // チャンネル数が選べない値
    public void 形式_選べる組み合わせか(int rate, int bits, int ch, bool expected)
    {
        Assert.Equal(expected, new RecordingFormat(rate, bits, ch).IsSupported);
    }

    [Fact]
    public void 形式_ファイルはPCM_入力はfloat_既定値は48kHz16bitステレオ()
    {
        var f = new RecordingFormat(44100, 24, 1);
        Assert.Equal(NAudio.Wave.WaveFormatEncoding.Pcm, f.ToFileFormat().Encoding);
        Assert.Equal(24, f.ToFileFormat().BitsPerSample);
        Assert.Equal(NAudio.Wave.WaveFormatEncoding.IeeeFloat, f.ToInputFormat().Encoding);
        Assert.Equal(1, f.ToInputFormat().Channels);
        Assert.Equal(new RecordingFormat(48000, 16, 2), RecordingFormat.Default);
    }

    // ── ChannelMapper ──

    [Fact]
    public void チャンネル変換_同じ数ならそのまま_端数のフレームは捨てる()
    {
        var dest = new float[4];
        int n = ChannelMapper.Map(new float[] { 1, 2, 3, 4, 5 }, 2, dest, 2);
        Assert.Equal(4, n);
        Assert.Equal(new float[] { 1, 2, 3, 4 }, dest);
    }

    [Fact]
    public void チャンネル変換_ステレオからモノラルは平均()
    {
        var dest = new float[2];
        Assert.Equal(2, ChannelMapper.Map(new float[] { 1, 3, -1, 1 }, 2, dest, 1));
        Assert.Equal(new float[] { 2, 0 }, dest);
    }

    [Fact]
    public void チャンネル変換_モノラルからステレオは複製()
    {
        var dest = new float[4];
        Assert.Equal(4, ChannelMapper.Map(new float[] { 1, 2 }, 1, dest, 2));
        Assert.Equal(new float[] { 1, 1, 2, 2 }, dest);
    }

    [Fact]
    public void チャンネル変換_引数が正しくない_例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ChannelMapper.Map(new float[2], 0, new float[2], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChannelMapper.Map(new float[2], 1, new float[2], 0));
        Assert.Throws<ArgumentException>(() => ChannelMapper.Map(new float[4], 1, new float[4], 2));
    }

    // ── RecordingSession ──

    [Fact]
    public async Task 録音_開始_書く_停止でWAVができる()
    {
        using var session = new RecordingSession(_files);
        Assert.Equal(RecordingState.Stopped, session.State);
        Assert.Equal(TimeSpan.Zero, session.Elapsed);
        string path = _temp.File("a.wav");
        session.Start(path, new RecordingFormat(48000, 16, 2), 2);
        Assert.Equal(RecordingState.Recording, session.State);
        Assert.Equal(2, session.InputChannels);
        float[] data = TestAudio.Sine(440, 48000, 4800, 2);
        session.Write(data);
        session.Write(data);
        Assert.Equal(0.2, session.Elapsed.TotalSeconds, 6);
        Assert.Equal(path, await session.StopAsync());
        Assert.Equal(RecordingState.Stopped, session.State);
        Assert.Equal(path, session.FilePath);
        Assert.Null(session.Failure);

        (float[] read, NAudio.Wave.WaveFormat format) = TestAudio.ReadWav(path);
        Assert.Equal(16, format.BitsPerSample);
        Assert.Equal(9600 * 2, read.Length);
        Assert.Equal(data[101], read[101], 3);
    }

    [Fact]
    public async Task 録音_停止するとファイルを閉じる()
    {
        Stream? created = null;
        _files.WrapStream = s => created = s;
        using var session = new RecordingSession(_files);
        session.Start(_temp.File("closed.wav"), RecordingFormat.Default, 2);
        await session.StopAsync();
        Assert.Throws<ObjectDisposedException>(() => created!.Position);   // Windows ではファイルが使用中のまま残らない
    }

    [Fact]
    public async Task 録音_24bitモノラル_入力ステレオを変換して書く()
    {
        using var session = new RecordingSession(_files);
        string path = _temp.File("b.wav");
        session.Start(path, new RecordingFormat(44100, 24, 1), 2);
        session.Write(new float[] { 0.5f, 0.25f, -0.5f, -0.25f });
        await session.StopAsync();
        (float[] read, NAudio.Wave.WaveFormat format) = TestAudio.ReadWav(path);
        Assert.Equal(24, format.BitsPerSample);
        Assert.Equal(1, format.Channels);
        Assert.Equal(new[] { 0.375f, -0.375f }, read.Select(v => MathF.Round(v, 4)));
    }

    [Fact]
    public async Task 録音_一時停止中は書かない_再開すると書く()
    {
        using var session = new RecordingSession(_files);
        string path = _temp.File("c.wav");
        Assert.False(session.Pause());    // 停止中は一時停止できない
        Assert.False(session.Resume());   // 停止中は再開できない
        session.Start(path, new RecordingFormat(48000, 16, 1), 1);
        session.Write(new float[100]);
        Assert.False(session.Resume());   // 録音中は再開できない
        Assert.True(session.Pause());
        Assert.Equal(RecordingState.Paused, session.State);
        Assert.False(session.Pause());    // 一時停止中は一時停止できない
        session.Write(new float[1000]);
        Assert.True(session.Resume());
        session.Write(new float[100]);
        await session.StopAsync();
        Assert.Equal(200, TestAudio.ReadWav(path).Samples.Length);
    }

    [Fact]
    public async Task 録音_停止中にWrite_何もしない_停止中にStop_null()
    {
        using var session = new RecordingSession(_files);
        session.Write(new float[10]);
        Assert.Null(await session.StopAsync());
    }

    [Fact]
    public void 録音_二重に開始_例外()
    {
        using var session = new RecordingSession(_files);
        session.Start(_temp.File("d.wav"), RecordingFormat.Default, 2);
        Assert.Throws<InvalidOperationException>(() => session.Start(_temp.File("e.wav"), RecordingFormat.Default, 2));
    }

    [Fact]
    public void 録音_引数が正しくない_例外()
    {
        using var session = new RecordingSession(_files);
        Assert.Throws<ArgumentNullException>(() => new RecordingSession(null!));
        Assert.Throws<ArgumentException>(() => session.Start(" ", RecordingFormat.Default, 2));
        Assert.Throws<ArgumentNullException>(() => session.Start("x.wav", null!, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => session.Start("x.wav", RecordingFormat.Default, 0));
    }

    [Fact]
    public void 録音_ファイルを作れない_例外で停止のまま()
    {
        _files.CreateError = new UnauthorizedAccessException("拒否");
        using var session = new RecordingSession(_files);
        Assert.Throws<UnauthorizedAccessException>(() => session.Start(_temp.File("f.wav"), RecordingFormat.Default, 2));
        Assert.Equal(RecordingState.Stopped, session.State);
    }

    [Fact]
    public void 録音_WAVの見出しを書けない_ストリームを閉じて例外()
    {
        Stream? created = null;
        _files.WrapStream = s => created = new LimitedStream(s, 0, new IOException("いっぱい"));
        using var session = new RecordingSession(_files);
        Assert.Throws<IOException>(() => session.Start(_temp.File("g.wav"), RecordingFormat.Default, 2));
        Assert.Equal(RecordingState.Stopped, session.State);
        Assert.Throws<ObjectDisposedException>(() => created!.Position);
    }

    [Fact]
    public async Task 録音_途中で書けなくなる_WriteFailedが発生し以降は書かない()
    {
        _files.WrapStream = s => new LimitedStream(s, 2000, new IOException("ディスクがいっぱい"));
        using var session = new RecordingSession(_files);
        var failed = new TaskCompletionSource<Exception>();
        session.WriteFailed += (_, e) => failed.TrySetResult(e);
        session.Start(_temp.File("h.wav"), new RecordingFormat(48000, 16, 1), 1);
        session.Write(new float[2000]);    // 4000 バイト → 失敗
        Exception error = await failed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsType<IOException>(error);
        session.Write(new float[10]);      // 失敗後は受け付けない
        await session.StopAsync();
        Assert.Same(error, session.Failure);
    }

    [Fact]
    public async Task 録音_失敗の購読がなくても止まらない()
    {
        _files.WrapStream = s => new LimitedStream(s, 100, new IOException("いっぱい"));
        using var session = new RecordingSession(_files);
        session.Start(_temp.File("i.wav"), new RecordingFormat(48000, 16, 1), 1);
        session.Write(new float[500]);
        session.Write(new float[500]);   // 裏で失敗済みかどうかによらず落ちない
        await session.StopAsync();
        Assert.IsType<IOException>(session.Failure);
    }

    [Fact]
    public void 録音_Disposeで録音中なら保存して止まる()
    {
        string path = _temp.File("j.wav");
        var session = new RecordingSession(_files);
        session.Start(path, new RecordingFormat(48000, 16, 1), 1);
        session.Write(new float[480]);
        session.Dispose();
        Assert.Equal(RecordingState.Stopped, session.State);
        Assert.Equal(480, TestAudio.ReadWav(path).Samples.Length);
    }

    // ── MonitorBuffer ──

    [Fact]
    public void モニター_書いた分を読める_足りない分は無音で常に要求数を返す()
    {
        var m = new MonitorBuffer(1000, 1);
        Assert.Equal(1, m.WaveFormat.Channels);
        Assert.Equal(NAudio.Wave.WaveFormatEncoding.IeeeFloat, m.WaveFormat.Encoding);
        m.Write(new float[] { 1, 2, 3 });
        Assert.Equal(3, m.BufferedSamples);
        var buffer = new float[5];
        Assert.Equal(5, m.Read(buffer));
        Assert.Equal(new float[] { 1, 2, 3, 0, 0 }, buffer);
        Assert.Equal(0, m.BufferedSamples);
    }

    [Fact]
    public void モニター_たまりすぎたら古い分を捨ててフレーム単位で遅れを抑える()
    {
        var m = new MonitorBuffer(1000, 2, maxLatencyMs: 10);   // 最大 10 フレーム＝20 サンプル
        float[] data = Enumerable.Range(1, 30).Select(i => (float)i).ToArray();
        m.Write(data);
        Assert.Equal(20, m.BufferedSamples);
        var buffer = new float[2];
        m.Read(buffer);
        Assert.Equal(new float[] { 11, 12 }, buffer);
    }

    [Fact]
    public void モニター_リングがいっぱいなら一番古いものを上書きする()
    {
        // リングは1秒分（10 サンプル）、遅れの上限はそれより大きい → リングあふれの処理を通る
        var m = new MonitorBuffer(10, 1, maxLatencyMs: 5000);
        m.Write(Enumerable.Range(1, 13).Select(i => (float)i).ToArray());
        Assert.Equal(10, m.BufferedSamples);
        var buffer = new float[10];
        m.Read(buffer);
        Assert.Equal(Enumerable.Range(4, 10).Select(i => (float)i), buffer);
    }

    [Fact]
    public void モニター_遅れの上限ちょうどは捨てない_端数は切り捨てて捨てる()
    {
        var m = new MonitorBuffer(1000, 2, maxLatencyMs: 2);   // 上限 4 サンプル
        m.Write(new float[] { 1, 2, 3, 4 });
        Assert.Equal(4, m.BufferedSamples);
        m.Write(new float[] { 5 });     // 超過 1 → フレームの端数なので捨てない
        Assert.Equal(5, m.BufferedSamples);
        m.Clear();
        Assert.Equal(0, m.BufferedSamples);
    }

    [Theory]
    [InlineData(0, 1, 100)]
    [InlineData(1000, 0, 100)]
    [InlineData(1000, 1, 0)]
    public void モニター_引数が0以下_例外(int rate, int ch, int latency)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MonitorBuffer(rate, ch, latency));
    }

    // ── LevelAccumulator ──

    [Fact]
    public void レベル_30分の1秒たまるまでは知らせない_たまったらピークを返して消す()
    {
        var acc = new LevelAccumulator();
        Assert.False(acc.Add(new float[] { 0.5f, 0.25f }, 2, 300, out float l, out float r));
        Assert.Equal(LevelMeter.FloorDb, l);
        Assert.Equal(LevelMeter.FloorDb, r);
        Assert.True(acc.Add(new float[] { 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f }, 2, 300, out l, out r));
        Assert.Equal(LevelMeter.ToDb(0.5), l, 3);
        Assert.Equal(LevelMeter.ToDb(0.25), r, 3);
        Assert.True(acc.Add(new float[20], 2, 300, out l, out _));
        Assert.Equal(LevelMeter.FloorDb, l);   // 前回の分は消えている
    }

    [Fact]
    public void レベル_モノラルは左右同じ()
    {
        var acc = new LevelAccumulator(updatesPerSecond: 1);
        Assert.True(acc.Add(new float[] { -0.5f, 0.1f }, 1, 2, out float l, out float r));
        Assert.Equal(l, r);
    }

    [Fact]
    public void レベル_引数が0以下_例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LevelAccumulator(0));
        var acc = new LevelAccumulator();
        Assert.Throws<ArgumentOutOfRangeException>(() => acc.Add(new float[2], 0, 100, out _, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => acc.Add(new float[2], 1, 0, out _, out _));
    }
}
