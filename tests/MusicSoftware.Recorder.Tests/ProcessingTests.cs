using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Recorder.Processing;

namespace MusicSoftware.Recorder.Tests;

/// <summary>FileEffectProcessor / WaveFileOpener / 既定の構成のテスト。</summary>
public class ProcessingTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeFileSystem _files = new();

    public void Dispose() => _temp.Dispose();

    private FileEffectProcessor Processor() => new(new WaveFileOpener(), _files);

    private string Source(int frames = 4800, int rate = 48000, int channels = 2)
    {
        string path = _temp.File("元.wav");
        TestAudio.WriteWav(path, TestAudio.Sine(440, rate, frames, channels), rate, channels);
        return path;
    }

    [Fact]
    public void 作成_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new FileEffectProcessor(null!, _files));
        Assert.Throws<ArgumentNullException>(() => new FileEffectProcessor(new WaveFileOpener(), null!));
    }

    [Fact]
    public void 処理_エフェクトなし_同じ長さで保存し進捗は1で終わる()
    {
        string src = Source();
        string dest = _temp.File("出力.wav");
        var progress = new List<double>();
        Processor().Process(src, dest, new List<EffectState>(), 16, new SyncProgress(progress.Add), CancellationToken.None);
        (float[] samples, NAudio.Wave.WaveFormat format) = TestAudio.ReadWav(dest);
        Assert.Equal(4800 * 2, samples.Length);
        Assert.Equal(2, format.Channels);
        Assert.Equal(1.0, progress[^1]);
        Assert.True(progress.Count >= 3);
    }

    [Fact]
    public void 処理_リバーブ_余韻の分だけ長くなる_24bit()
    {
        string src = Source(4800, 8000, 1);
        string dest = _temp.File("出力.wav");
        var states = new List<EffectState> { new() { Type = "reverb", Values = { ["decay"] = 0.5f } } };
        Processor().Process(src, dest, states, 24, null, CancellationToken.None);
        (float[] samples, NAudio.Wave.WaveFormat format) = TestAudio.ReadWav(dest);
        Assert.Equal(24, format.BitsPerSample);
        Assert.Equal(4800 + 4000, samples.Length);
    }

    [Fact]
    public async Task 処理_非同期でも動く()
    {
        string src = Source();
        string dest = _temp.File("出力.wav");
        await Processor().ProcessAsync(src, dest, new List<EffectState>(), 16, null, CancellationToken.None);
        Assert.True(File.Exists(dest));
    }

    [Fact]
    public void 処理_中止すると作りかけのファイルを消す()
    {
        string src = Source(48000);
        string dest = _temp.File("出力.wav");
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress(_ => cts.Cancel());
        Assert.Throws<OperationCanceledException>(() => Processor().Process(src, dest, new List<EffectState>(), 16, progress, cts.Token));
        Assert.False(File.Exists(dest));
        Assert.Contains(dest, _files.Deleted);
    }

    [Fact]
    public void 処理_始める前に中止済み_ファイルを作らない()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => Processor().Process(Source(), _temp.File("出力.wav"), new List<EffectState>(), 16, null, cts.Token));
        Assert.Empty(_files.Deleted);
    }

    [Fact]
    public void 処理_書けない_作りかけを消そうとし_消せなくても元の例外を返す()
    {
        _files.WrapStream = s => new LimitedStream(s, 1000, new IOException("いっぱい"));
        _files.DeleteError = new UnauthorizedAccessException("消せない");
        string dest = _temp.File("出力.wav");
        Assert.Throws<IOException>(() => Processor().Process(Source(), dest, new List<EffectState>(), 16, null, CancellationToken.None));
        Assert.Contains(dest, _files.Deleted);
    }

    [Fact]
    public void 処理_開けないファイル_例外()
    {
        File.WriteAllText(_temp.File("壊れ.wav"), "not wave");
        Assert.ThrowsAny<Exception>(() => Processor().Process(_temp.File("壊れ.wav"), _temp.File("出力.wav"), new List<EffectState>(), 16, null, CancellationToken.None));
    }

    [Fact]
    public void 処理_引数が正しくない_例外()
    {
        FileEffectProcessor p = Processor();
        var none = new List<EffectState>();
        Assert.Throws<ArgumentException>(() => p.Process(" ", "b.wav", none, 16, null, default));
        Assert.Throws<ArgumentException>(() => p.Process("a.wav", "", none, 16, null, default));
        Assert.Throws<ArgumentNullException>(() => p.Process("a.wav", "b.wav", null!, 16, null, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => p.Process("a.wav", "b.wav", none, 8, null, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => p.Process("a.wav", "b.wav", none, 32, null, default));
        Assert.Throws<ArgumentException>(() => p.Process(_temp.File("a.wav"), _temp.File("A.WAV"), none, 24, null, default));
    }

    // ── WaveFileOpener ──

    [Fact]
    public void WAVを開く_長さとサンプル_壊れていれば長さはnull()
    {
        string src = Source(4800);
        var opener = new WaveFileOpener();
        Assert.Contains("*.wav", opener.DialogFilter);
        using (IAudioFile file = opener.Open(src))
        {
            Assert.Equal(0.1, file.TotalTime.TotalSeconds, 3);
            Assert.Equal(2, file.Samples.WaveFormat.Channels);
        }

        Assert.Equal(0.1, opener.TryGetDuration(src)!.Value.TotalSeconds, 3);
        File.WriteAllText(_temp.File("x.wav"), "x");
        Assert.Null(opener.TryGetDuration(_temp.File("x.wav")));
        Assert.Null(opener.TryGetDuration(_temp.File("ない.wav")));
    }

    [Fact]
    public void WAVを開く_float変換できない形式_読み手を閉じて例外()
    {
        // 8bit 以外の μ-law など ToSampleProvider が扱えない形式
        string path = _temp.File("mulaw.wav");
        using (var w = new NAudio.Wave.WaveFileWriter(path, NAudio.Wave.WaveFormat.CreateMuLawFormat(8000, 1)))
        {
            w.Write(new byte[100], 0, 100);
        }

        Assert.ThrowsAny<Exception>(() => new WaveFileOpener().Open(path));
        File.Delete(path);   // 閉じられていれば消せる
    }

    // ── 既定の構成 ──

    [Fact]
    public void 既定の構成_ごみ箱とMP3は使えない_保存先はMusicSoftwareP1の下()
    {
        RecorderPlatform p = RecorderPlatform.CreateDefault();
        Assert.Same(PhysicalRecorderFileSystem.Instance, p.FileSystem);
        Assert.IsType<WaveFileOpener>(p.FileOpener);
        Assert.False(p.Mp3Encoder.IsAvailable);
        Assert.Throws<NotSupportedException>(() => p.Mp3Encoder.Encode("a", "b", 192));
        Assert.Throws<NotSupportedException>(() => p.RecycleBin.MoveToRecycleBin("a"));
        Assert.Contains(Path.Combine("MusicSoftwareP1", "録音"), p.DefaultRecordingFolder);
        Assert.Contains(Path.Combine("MusicSoftwareP1", "presets", "effects"), p.PresetFolder);
        Assert.InRange(p.Clock(), DateTime.Now.AddMinutes(-1), DateTime.Now.AddMinutes(1));
        Assert.Null(p.TunerScheduler);
    }

    [Fact]
    public void 本物のファイル操作()
    {
        IRecorderFileSystem fs = PhysicalRecorderFileSystem.Instance;
        string dir = _temp.File("sub");
        fs.CreateDirectory(dir);
        Assert.True(fs.DirectoryExists(dir));
        string a = Path.Combine(dir, "a.txt");
        fs.WriteAllText(a, "あいう");
        Assert.True(fs.FileExists(a));
        Assert.Equal("あいう", fs.ReadAllText(a));
        Assert.Equal(9, fs.GetLength(a));
        Assert.InRange(fs.GetLastWriteTime(a), DateTime.Now.AddMinutes(-1), DateTime.Now.AddMinutes(1));
        Assert.Single(fs.EnumerateFiles(dir, "*.txt"));
        string b = Path.Combine(dir, "b.txt");
        fs.Move(a, b);
        fs.WriteAllText(a, "x");
        Assert.Throws<IOException>(() => fs.Move(a, b));   // 上書きしない
        using (Stream s = fs.Create(Path.Combine(dir, "c.bin")))
        {
            s.WriteByte(1);
        }

        fs.Delete(b);
        Assert.False(fs.FileExists(b));
    }

    /// <summary>同期で呼ぶ IProgress（Progress&lt;T&gt; はスレッドプールで呼ぶため）。</summary>
    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
