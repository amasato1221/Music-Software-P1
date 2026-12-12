using MusicSoftware.Recorder.Comping;
using MusicSoftware.Recorder.Recording;

namespace MusicSoftware.Recorder.Tests;

/// <summary>テイク録音の保存まわり：TakeRecorder（WAV への分割書き込み）と TakeFolderStore。</summary>
public sealed class TakeRecorderTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeFileSystem _files = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>1拍 = 12000 フレーム（48kHz、240BPM）、2拍子1小節 → 1周 24000 フレーム。</summary>
    private static LoopSettings FastLoop(int countIn = 0, int latencyMs = 0) =>
        new() { Bpm = 240, BeatsPerBar = 2, Bars = 1, CountInBars = countIn, LatencyMs = latencyMs };

    private string NewFolder()
    {
        string path = _temp.File("t" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(path);
        return path;
    }

    // ── TakeRecorder ──

    [Fact]
    public void 録音_引数の検査と二重開始()
    {
        Assert.Throws<ArgumentNullException>(() => new TakeRecorder(null!));
        using var r = new TakeRecorder(_files);
        string folder = NewFolder();
        var format = new RecordingFormat(48000, 16, 1);
        Assert.Throws<ArgumentException>(() => r.Start(" ", FastLoop(), format, 1));
        Assert.Throws<ArgumentNullException>(() => r.Start(folder, null!, format, 1));
        Assert.Throws<ArgumentNullException>(() => r.Start(folder, FastLoop(), null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Start(folder, FastLoop(), format, 0));
        r.Start(folder, FastLoop(), format, 1);
        Assert.Throws<InvalidOperationException>(() => r.Start(folder, FastLoop(), format, 1));
    }

    [Fact]
    public async Task 録音_止めていれば書かない_止めた結果はnull()
    {
        using var r = new TakeRecorder(_files);
        Assert.False(r.IsRecording);
        r.Write(new float[100]);
        Assert.Equal(0, r.InputFrames);
        Assert.Equal(0, r.CompletedTakes);
        Assert.Null(await r.StopAsync());
    }

    [Fact]
    public async Task 録音_カウントインと遅れ補正を捨てて1周ごとのWAVに分ける_ステレオ入力をモノラルに()
    {
        using var r = new TakeRecorder(_files);
        string folder = NewFolder();
        // カウントイン 1小節（24000）＋遅れ補正 10ms（480）を捨てる
        r.Start(folder, FastLoop(countIn: 1, latencyMs: 10), new RecordingFormat(48000, 16, 1), 2);
        Assert.True(r.IsRecording);
        int total = 24000 + 480 + 24000 * 2 + 12000;   // 2周＋半周（1拍＝最小を満たすので残す）
        float[] input = TestAudio.Sine(440, 48000, total, 2);
        for (int i = 0; i < input.Length; i += 9600)
        {
            r.Write(input.AsSpan(i, Math.Min(9600, input.Length - i)));
        }

        Assert.Equal(total, r.InputFrames);
        TakeRecordingResult? result = await r.StopAsync();
        Assert.False(r.IsRecording);
        Assert.NotNull(result);
        Assert.Null(result.Failure);
        Assert.Equal(folder, result.Folder);
        Assert.Equal(new[] { 1, 2, 3 }, result.Takes.Select(t => t.Index));
        Assert.Equal(new long[] { 24000, 24000, 12000 }, result.Takes.Select(t => t.Frames));
        (float[] samples, NAudio.Wave.WaveFormat format) = TestAudio.ReadWav(Path.Combine(folder, "take_02.wav"));
        Assert.Equal(1, format.Channels);
        Assert.Equal(24000, samples.Length);
        Assert.Equal(3, r.CompletedTakes);
    }

    [Fact]
    public async Task 録音_自動の遅れ補正の分も頭から捨てる()
    {
        using var r = new TakeRecorder(_files);
        string folder = NewFolder();
        // 手動 10ms（480）＋自動 15ms（720）＝ 1200 フレームを捨てる
        r.Start(folder, FastLoop(latencyMs: 10), new RecordingFormat(48000, 16, 1), 1, autoLatencyMs: 15);
        r.Write(new float[1200 + 24000]);
        TakeRecordingResult? result = await r.StopAsync();
        Assert.Equal(new long[] { 24000 }, result!.Takes.Select(t => t.Frames));
    }

    [Fact]
    public async Task 録音_1拍に満たない最後のテイクは消す()
    {
        using var r = new TakeRecorder(_files);
        string folder = NewFolder();
        r.Start(folder, FastLoop(), new RecordingFormat(48000, 16, 1), 1);
        r.Write(new float[24000 + 100]);
        TakeRecordingResult? result = await r.StopAsync();
        Assert.Single(result!.Takes);
        Assert.False(File.Exists(Path.Combine(folder, "take_02.wav")));
        Assert.Contains(Path.Combine(folder, "take_02.wav"), _files.Deleted);
    }

    [Fact]
    public async Task 録音_捨てるテイクが消せなくても結果は変わらない()
    {
        using var r = new TakeRecorder(_files);
        string folder = NewFolder();
        _files.DeleteError = new IOException("使用中");
        r.Start(folder, FastLoop(), new RecordingFormat(48000, 16, 1), 1);
        r.Write(new float[100]);
        TakeRecordingResult? result = await r.StopAsync();
        Assert.Empty(result!.Takes);
        Assert.Null(result.Failure);
    }

    [Fact]
    public async Task 録音_ファイルを作れないとFailure_テイクなし()
    {
        using var r = new TakeRecorder(_files);
        _files.CreateError = new UnauthorizedAccessException("拒否");
        r.Start(NewFolder(), FastLoop(), new RecordingFormat(48000, 16, 1), 1);
        r.Write(new float[30000]);
        TakeRecordingResult? result = await r.StopAsync();
        Assert.IsType<UnauthorizedAccessException>(result!.Failure);
        Assert.Empty(result.Takes);
    }

    [Fact]
    public async Task 録音_途中で書けなくなるとそれまでのテイクだけ残す()
    {
        using var r = new TakeRecorder(_files);
        // 2本目のファイルから容量不足にする
        int created = 0;
        _files.WrapStream = s => ++created >= 2 ? new LimitedStream(s, 100, new IOException("容量不足")) : s;
        r.Start(NewFolder(), FastLoop(), new RecordingFormat(48000, 16, 1), 1);
        r.Write(new float[24000 * 3]);
        TakeRecordingResult? result = await r.StopAsync();
        Assert.IsType<IOException>(result!.Failure);
        Assert.Single(result.Takes);
    }

    [Fact]
    public async Task 録音_ファイルを閉じるときに失敗したらそのテイクは残さない()
    {
        using var r = new TakeRecorder(_files);
        string folder = NewFolder();
        _files.WrapStream = s => new FlushFailStream(s);
        r.Start(folder, FastLoop(), new RecordingFormat(48000, 16, 1), 1);
        r.Write(new float[24000]);
        TakeRecordingResult? result = await r.StopAsync();
        Assert.IsType<IOException>(result!.Failure);
        Assert.Empty(result.Takes);
        Assert.Contains(Path.Combine(folder, "take_01.wav"), _files.Deleted);
    }

    /// <summary>Flush で例外を出すストリーム（閉じるときの書き込み失敗の再現）。</summary>
    private sealed class FlushFailStream(Stream inner) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => throw new IOException("閉じられない");
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    [Fact]
    public async Task 録音_上限のテイク数で止まる()
    {
        using var r = new TakeRecorder(_files);
        r.Start(NewFolder(), FastLoop(), new RecordingFormat(48000, 16, 1), 1);
        r.Write(new float[24000 * (TakeRecorder.MaxTakes + 2)]);
        await WaitUntil(() => r.IsFull);
        TakeRecordingResult? result = await r.StopAsync();
        Assert.Equal(TakeRecorder.MaxTakes, result!.Takes.Count);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > limit)
            {
                throw new TimeoutException();
            }

            await Task.Delay(10);
        }
    }

    // ── TakeFolderStore ──

    [Fact]
    public void 保存先_作成_同名があれば連番()
    {
        Assert.Throws<ArgumentNullException>(() => new TakeFolderStore(null!));
        var store = new TakeFolderStore(_files);
        string root = TakeFolderStore.RootOf(_temp.Path);
        Assert.Equal(Path.Combine(_temp.Path, "テイク"), root);
        var now = new DateTime(2026, 12, 8, 10, 0, 0);
        string a = store.CreateNew(root, now);
        string b = store.CreateNew(root, now);
        string c = store.CreateNew(root, now);
        Assert.Equal("テイク_20261208_100000", Path.GetFileName(a));
        Assert.Equal("テイク_20261208_100000_2", Path.GetFileName(b));
        Assert.Equal("テイク_20261208_100000_3", Path.GetFileName(c));
        Assert.True(Directory.Exists(c));
    }

    private static TakeFolder ValidInfo() => new()
    {
        SampleRate = 48000,
        Channels = 1,
        BitDepth = 16,
        LoopFrames = 100,
        Bpm = 120,
        BeatsPerBar = 4,
        Bars = 1,
        Takes = new List<TakeInfo> { new() { Index = 1, FileName = "take_01.wav", Frames = 100 } },
        Comp = new List<CompSegment> { new(0, 40, 1), new(40, 100, 1) },
    };

    [Fact]
    public void 保存先_保存と読み込み()
    {
        var store = new TakeFolderStore(_files);
        string folder = NewFolder();
        Assert.Throws<ArgumentNullException>(() => store.Save(folder, null!));
        store.Save(folder, ValidInfo());
        TakeFolder loaded = store.Load(folder);
        Assert.Equal(1, loaded.Version);
        Assert.Equal(48000, loaded.SampleRate);
        Assert.Equal(100, loaded.LoopFrames);
        Assert.Equal(CompRenderer.DefaultCrossfadeMs, loaded.CrossfadeMs);
        Assert.Equal("take_01.wav", loaded.Takes.Single().FileName);
        Assert.Equal(new[] { new CompSegment(0, 40, 1), new CompSegment(40, 100, 1) }, loaded.Comp);
    }

    [Fact]
    public void 保存先_ファイルがない_壊れている_読めない_は例外()
    {
        var store = new TakeFolderStore(_files);
        string folder = NewFolder();
        Assert.Throws<TakeFolderException>(() => store.Load(folder));          // ない
        File.WriteAllText(Path.Combine(folder, TakeFolder.InfoFileName), "{ 壊れ");
        Assert.Throws<TakeFolderException>(() => store.Load(folder));          // JSON でない
        File.WriteAllText(Path.Combine(folder, TakeFolder.InfoFileName), "null");
        Assert.Throws<TakeFolderException>(() => store.Load(folder));          // null
        store.Save(folder, ValidInfo());
        _files.ReadError = new UnauthorizedAccessException("拒否");
        Assert.Throws<TakeFolderException>(() => store.Load(folder));          // 読めない
    }

    /// <summary>
    /// 内容の検査（複数条件網羅）：SampleRate ≦ 0、Channels が 1～2 以外、LoopFrames ≦ 0、テイクなし のどれか1つでも当てはまれば例外。
    /// </summary>
    [Theory]
    [InlineData(48000, 1, 100, 1, false)]
    [InlineData(48000, 2, 100, 1, false)]
    [InlineData(0, 1, 100, 1, true)]
    [InlineData(48000, 0, 100, 1, true)]
    [InlineData(48000, 3, 100, 1, true)]
    [InlineData(48000, 1, 0, 1, true)]
    [InlineData(48000, 1, 100, 0, true)]
    [InlineData(0, 3, 0, 0, true)]
    public void 保存先_内容の検査(int rate, int channels, long loopFrames, int takes, bool throws)
    {
        var store = new TakeFolderStore(_files);
        string folder = NewFolder();
        TakeFolder info = ValidInfo();
        info.SampleRate = rate;
        info.Channels = channels;
        info.LoopFrames = loopFrames;
        info.Takes = info.Takes.Take(takes).ToList();
        store.Save(folder, info);
        if (throws)
        {
            Assert.Throws<TakeFolderException>(() => store.Load(folder));
        }
        else
        {
            Assert.Equal(channels, store.Load(folder).Channels);
        }
    }

    [Fact]
    public void 一覧_フォルダがなければ空_情報のあるフォルダだけ新しい順()
    {
        var store = new TakeFolderStore(_files);
        string root = _temp.File("root");
        Assert.Empty(store.List(root));
        Directory.CreateDirectory(Path.Combine(root, "情報なし"));
        string older = Path.Combine(root, "古い");
        string newer = Path.Combine(root, "新しい");
        foreach (string d in new[] { older, newer })
        {
            Directory.CreateDirectory(d);
            store.Save(d, ValidInfo());
            File.WriteAllBytes(Path.Combine(d, "take_01.wav"), new byte[1]);
        }

        File.WriteAllBytes(Path.Combine(newer, "take_02.wav"), new byte[1]);
        File.SetLastWriteTime(Path.Combine(older, TakeFolder.InfoFileName), new DateTime(2026, 1, 1));
        File.SetLastWriteTime(Path.Combine(newer, TakeFolder.InfoFileName), new DateTime(2026, 6, 1));
        IReadOnlyList<TakeFolderEntry> list = store.List(root);
        Assert.Equal(new[] { "新しい", "古い" }, list.Select(e => e.Name));
        Assert.Equal(new[] { 2, 1 }, list.Select(e => e.TakeCount));
        Assert.Equal(newer, list[0].Path);
    }

    [Fact]
    public void 一覧_同じ日時は名前順_フォルダ一覧の取得を差し替えられる()
    {
        string root = _temp.File("root2");
        Directory.CreateDirectory(root);
        var time = new DateTime(2026, 3, 3);
        foreach (string name in new[] { "b", "a" })
        {
            string d = Path.Combine(root, name);
            Directory.CreateDirectory(d);
            new TakeFolderStore(_files).Save(d, ValidInfo());
            File.SetLastWriteTime(Path.Combine(d, TakeFolder.InfoFileName), time);
        }

        var store = new TakeFolderStore(_files, dir => Directory.EnumerateDirectories(dir).OrderByDescending(x => x));
        Assert.Equal(new[] { "a", "b" }, store.List(root).Select(e => e.Name));
    }
}
