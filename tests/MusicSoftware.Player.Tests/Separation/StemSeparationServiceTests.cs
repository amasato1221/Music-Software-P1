using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>分離して保存する処理・保存先の名前・混ぜた書き出しのテスト。</summary>
public class StemSeparationServiceTests
{
    private static readonly string Out = Path.Combine(SeparationFixture.SaveFolder, "曲");

    private static string StemPath(string folder, StemKind kind) => Path.Combine(folder, StemKinds.FileName(kind));

    // ───────────── 保存先の名前 ─────────────

    [Fact]
    public void 保存先は曲名のフォルダで同じ名前があれば番号を付ける()
    {
        var f = new SeparationFixture();
        using var service = new StemSeparationService(f.Deps);

        Assert.Equal(Out, service.MakeOutputFolder(SeparationFixture.SaveFolder, SeparationFixture.Song));

        f.Directories.Add(Out);
        Assert.Equal(Out + " (2)", service.MakeOutputFolder(SeparationFixture.SaveFolder, SeparationFixture.Song));

        f.Directories.Add(Out + " (2)");
        Assert.Equal(Out + " (3)", service.MakeOutputFolder(SeparationFixture.SaveFolder, SeparationFixture.Song));
    }

    [Theory]
    [InlineData("a:b*c?d\"e<f>g|h", "a_b_c_d_e_f_g_h")]
    [InlineData("tab\there", "tab_here")]   // 制御文字
    [InlineData("  名前.. ", "名前")]        // 前後の空白と末尾のドット
    [InlineData("...", "曲")]                // 何も残らない
    [InlineData("", "曲")]
    [InlineData("普通の名前", "普通の名前")]
    public void フォルダ名に使えない文字を置き換える(string name, string expected)
    {
        Assert.Equal(expected, StemSeparationService.SanitizeName(name));
    }

    [Fact]
    public void 保存先の名前の引数が空なら例外()
    {
        using var service = new StemSeparationService(new SeparationFixture().Deps);
        Assert.Throws<ArgumentException>(() => service.MakeOutputFolder(" ", "a.mp3"));
        Assert.Throws<ArgumentException>(() => service.MakeOutputFolder("x", " "));
        Assert.Throws<ArgumentNullException>(() => new StemSeparationService(null!));
    }

    // ───────────── 分離 ─────────────

    [Fact]
    public void 分離して4つのWAVを保存し進み具合を0から1で返す()
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, 300);
        using var service = new StemSeparationService(f.Deps);
        var progress = new List<double>();

        StemSeparationResult result = service.Separate(SeparationFixture.Song, Out, progress.Add, CancellationToken.None);

        Assert.Equal(Out, result.Folder);
        Assert.Equal(StemKinds.All, result.Files.Select(x => x.Kind));
        Assert.Contains(Out, f.Directories);
        float[] song = SeparationFixture.MakeStereo(300);
        foreach (var (kind, path) in result.Files)
        {
            Assert.Equal(StemPath(Out, kind), path);
            float[] samples = SeparationFixture.ReadWav(f.Files[path]);
            Assert.Equal(600, samples.Length);
            // 偽物のモデルはパート番号＋1 倍にする
            Assert.Equal(song[201] * ((int)kind + 1), samples[201], 4);
        }

        Assert.NotEmpty(progress);
        Assert.Equal(1.0, progress[^1], 3);
        Assert.All(progress, p => Assert.InRange(p, 0, 1));
        Assert.True(f.Decoders.Single() is ArrayDecoder { Disposed: true });
    }

    [Fact]
    public void 長さが分からない曲や進み具合なしでも分離できる()
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, 100, reportedLength: TimeSpan.Zero);
        using var service = new StemSeparationService(f.Deps);
        var progress = new List<double>();

        service.Separate(SeparationFixture.Song, Out, progress.Add, CancellationToken.None);
        Assert.Empty(progress);   // 長さ 0 → 進み具合は出さない

        f.AddSong(SeparationFixture.Song, 100);
        service.Separate(SeparationFixture.Song, Out + "2", null, CancellationToken.None);
        Assert.True(f.Files.ContainsKey(StemPath(Out + "2", StemKind.Vocals)));
    }

    [Fact]
    public void 進み具合は1を超えない()
    {
        var f = new SeparationFixture();
        f.InstallModel();
        // 表示上の長さより実際の音が長い
        f.AddSong(SeparationFixture.Song, 300, reportedLength: TimeSpan.FromSeconds(100.0 / 44100));
        using var service = new StemSeparationService(f.Deps);
        var progress = new List<double>();

        service.Separate(SeparationFixture.Song, Out, progress.Add, CancellationToken.None);

        Assert.Equal(1.0, progress.Max());
    }

    [Fact]
    public void モデルは一度開いたら使い回し閉じるときに破棄する()
    {
        var f = new SeparationFixture();
        var model = new FakeStemModel();
        f.ModelFactory = _ => model;
        f.AddSong(SeparationFixture.Song, 50);
        var service = new StemSeparationService(f.Deps);

        service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None);
        service.Separate(SeparationFixture.Song, Out + "2", null, CancellationToken.None);
        Assert.Single(f.OpenedModels);
        Assert.Equal(f.ModelPath, f.OpenedModels[0]);

        service.Dispose();
        Assert.True(model.Disposed);
        service.Dispose();   // 2回目も問題ない
    }

    [Fact]
    public void モデルが開けなければStemModelLoadException()
    {
        var f = new SeparationFixture { ModelFactory = _ => throw new InvalidDataException("壊れています") };
        f.AddSong(SeparationFixture.Song, 50);
        using var service = new StemSeparationService(f.Deps);

        var ex = Assert.Throws<StemModelLoadException>(() => service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None));
        Assert.Equal("壊れています", ex.Message);
        Assert.IsType<InvalidDataException>(ex.InnerException);
    }

    [Fact]
    public void 途中で失敗したら書きかけのファイルと作ったフォルダを消す()
    {
        var f = new SeparationFixture { ModelFactory = _ => new FakeStemModel { ThrowOnRun = new InvalidOperationException("失敗"), ThrowAfterRuns = 1 } };
        f.AddSong(SeparationFixture.Song, 500);
        using var service = new StemSeparationService(f.Deps);

        Assert.Throws<InvalidOperationException>(() => service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None));

        Assert.All(StemKinds.All, k => Assert.Contains(StemPath(Out, k), f.Deleted));
        Assert.DoesNotContain(f.Files.Keys, k => k.StartsWith(Out, StringComparison.Ordinal));
        Assert.Equal(new[] { Out }, f.DeletedDirectories);
    }

    [Fact]
    public void もとからあったフォルダは消さない()
    {
        var f = new SeparationFixture();
        f.Directories.Add(Out);
        f.AddSong(SeparationFixture.Song, 500);
        using var service = new StemSeparationService(f.Deps);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => service.Separate(SeparationFixture.Song, Out, null, cts.Token));

        Assert.Empty(f.DeletedDirectories);
        Assert.Contains(Out, f.Directories);
    }

    [Fact]
    public void ファイルを作れなければ作った分だけ閉じて消す()
    {
        var f = new SeparationFixture { OpenWriteThrows = p => p.EndsWith("other.wav", StringComparison.Ordinal) };
        f.AddSong(SeparationFixture.Song, 50);
        using var service = new StemSeparationService(f.Deps);

        Assert.Throws<IOException>(() => service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None));

        Assert.False(f.Files.ContainsKey(StemPath(Out, StemKind.Drums)));
        Assert.Contains(StemPath(Out, StemKind.Vocals), f.Deleted);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void 後片付けに失敗しても元の例外を返す(Type cleanupError)
    {
        var f = new SeparationFixture
        {
            ModelFactory = _ => new FakeStemModel { ThrowOnRun = new InvalidOperationException("失敗") },
            DeleteThrows = (Exception)Activator.CreateInstance(cleanupError)!,
            DeleteDirectoryThrows = (Exception)Activator.CreateInstance(cleanupError)!,
        };
        f.AddSong(SeparationFixture.Song, 50);
        using var service = new StemSeparationService(f.Deps);

        var ex = Assert.Throws<InvalidOperationException>(() => service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None));
        Assert.Equal("失敗", ex.Message);
    }

    [Fact]
    public void 後片付けで想定外の例外が出たらそちらを返す()
    {
        var f = new SeparationFixture
        {
            ModelFactory = _ => new FakeStemModel { ThrowOnRun = new InvalidOperationException("失敗") },
            DeleteThrows = new FormatException("想定外"),
        };
        f.AddSong(SeparationFixture.Song, 50);
        using var service = new StemSeparationService(f.Deps);

        Assert.Throws<FormatException>(() => service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None));
    }

    [Fact]
    public void 曲を開けなければフォルダを作らずに例外()
    {
        var f = new SeparationFixture { OpenDecoderThrows = new FileNotFoundException("無い") };
        using var service = new StemSeparationService(f.Deps);

        Assert.Throws<FileNotFoundException>(() => service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None));
        Assert.DoesNotContain(Out, f.Directories);
    }

    [Fact]
    public void 分離の引数が空なら例外()
    {
        using var service = new StemSeparationService(new SeparationFixture().Deps);
        Assert.Throws<ArgumentException>(() => service.Separate(" ", Out, null, CancellationToken.None));
        Assert.Throws<ArgumentException>(() => service.Separate("a.mp3", " ", null, CancellationToken.None));
    }

    // ───────────── ボーカルのない曲 ─────────────

    private static string Temp(string folder) => Path.Combine(folder, StemSeparationService.MergedTempFileName);

    private static SeparationFixture WithVocalGain(float vocalGain)
    {
        var f = new SeparationFixture { ModelFactory = _ => new FakeStemModel { StemGain = s => s == 3 ? vocalGain : s + 1 } };
        f.AddSong(SeparationFixture.Song, 300);
        return f;
    }

    [Fact]
    public void ボーカルなしはその他にボーカルを足して3つで保存する()
    {
        var f = WithVocalGain(4f);
        using var service = new StemSeparationService(f.Deps);

        StemSeparationResult result = service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Absent);

        Assert.True(result.VocalsMerged);
        Assert.Equal(new[] { StemKind.Drums, StemKind.Bass, StemKind.Other }, result.Files.Select(x => x.Kind));
        Assert.False(f.Files.ContainsKey(StemPath(Out, StemKind.Vocals)));
        Assert.False(f.Files.ContainsKey(Temp(Out)));
        Assert.Empty(f.Moves);
        float[] song = SeparationFixture.MakeStereo(300);
        float[] other = SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Other)]);
        Assert.Equal(song[201] * 7, other[201], 4);   // その他 3 倍＋ボーカル 4 倍
    }

    [Fact]
    public void 自動判定でボーカルが大きければ4つのまま一時ファイルを消す()
    {
        var f = WithVocalGain(4f);
        using var service = new StemSeparationService(f.Deps);

        StemSeparationResult result = service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Auto);

        Assert.False(result.VocalsMerged);
        Assert.Equal(StemKinds.All, result.Files.Select(x => x.Kind));
        Assert.Contains(Temp(Out), f.Deleted);
        Assert.False(f.Files.ContainsKey(Temp(Out)));
        Assert.All(StemKinds.All, k => Assert.True(f.Files.ContainsKey(StemPath(Out, k))));
        float[] song = SeparationFixture.MakeStereo(300);
        Assert.Equal(song[201] * 3, SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Other)])[201], 4);
    }

    [Fact]
    public void 自動判定でボーカルがとても小さければその他にまとめて3つにする()
    {
        var f = WithVocalGain(0.01f);
        using var service = new StemSeparationService(f.Deps);

        StemSeparationResult result = service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Auto);

        Assert.True(result.VocalsMerged);
        Assert.Equal(new[] { StemKind.Drums, StemKind.Bass, StemKind.Other }, result.Files.Select(x => x.Kind));
        Assert.Equal(new[] { (Temp(Out), StemPath(Out, StemKind.Other)) }, f.Moves);
        Assert.False(f.Files.ContainsKey(StemPath(Out, StemKind.Vocals)));
        Assert.False(f.Files.ContainsKey(Temp(Out)));
        float[] song = SeparationFixture.MakeStereo(300);
        Assert.Equal(song[201] * 3.01f, SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Other)])[201], 4);
    }

    [Fact]
    public void ボーカルの扱いを省略するとありと同じで一時ファイルを作らない()
    {
        var f = WithVocalGain(0f);   // ボーカルが無音でも、ありなら4つのまま
        using var service = new StemSeparationService(f.Deps);

        StemSeparationResult result = service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None);

        Assert.False(result.VocalsMerged);
        Assert.Equal(StemKinds.All, result.Files.Select(x => x.Kind));
        Assert.DoesNotContain(Temp(Out), f.Deleted);
        Assert.Empty(f.Moves);
    }

    [Fact]
    public void 自動判定で一時ファイルを作れなければ作った分を消す()
    {
        var f = WithVocalGain(4f);
        f.OpenWriteThrows = p => p == Temp(Out);
        using var service = new StemSeparationService(f.Deps);

        Assert.Throws<IOException>(() => service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Auto));

        Assert.All(StemKinds.All, k => Assert.Contains(StemPath(Out, k), f.Deleted));
        Assert.Contains(Temp(Out), f.Deleted);
        Assert.DoesNotContain(f.Files.Keys, k => k.StartsWith(Out, StringComparison.Ordinal));
    }

    [Fact]
    public void 自動判定の後始末に失敗したら例外を返す()
    {
        var f = WithVocalGain(0.01f);
        f.DeleteThrows = new IOException("消せません");
        using var service = new StemSeparationService(f.Deps);

        var ex = Assert.Throws<IOException>(() => service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Auto));
        Assert.Equal("消せません", ex.Message);
    }

    // ───────────── 分離済みのファイルを探す ─────────────

    [Fact]
    public void フォルダにあるパートのファイルだけを返す()
    {
        var f = new SeparationFixture();
        f.Files[StemPath(Out, StemKind.Bass)] = [];
        f.Files[StemPath(Out, StemKind.Vocals)] = [];
        using var service = new StemSeparationService(f.Deps);

        var found = service.FindStemFiles(Out);

        Assert.Equal(new[] { StemKind.Bass, StemKind.Vocals }, found.Select(x => x.Kind));
        Assert.Empty(service.FindStemFiles(Path.Combine(Out, "空")));
        Assert.Throws<ArgumentException>(() => service.FindStemFiles(" "));
    }

    // ───────────── 混ぜて書き出す ─────────────

    private static SeparationFixture WithStems(out List<string> files)
    {
        var f = new SeparationFixture();
        files = new List<string>();
        float[][] data =
        [
            [0.1f, 0.1f, 0.1f, 0.1f],        // 2 フレーム
            [0.2f, 0.2f, 0.2f, 0.2f, 0.2f, 0.2f], // 3 フレーム（いちばん長い）
            [0.4f, 0.4f],                     // 1 フレーム
        ];
        for (int i = 0; i < data.Length; i++)
        {
            string path = Path.Combine(Out, $"s{i}.wav");
            f.Files[path] = SeparationFixture.MakeWav(data[i]);
            files.Add(path);
        }

        return f;
    }

    [Fact]
    public void 音量をかけて混ぜ長いパートに合わせて書き出す()
    {
        var f = WithStems(out var files);
        using var service = new StemSeparationService(f.Deps);
        string output = Path.Combine(Out, "mix.wav");

        service.ExportMix(files, [1f, 0.5f, 0f], output, CancellationToken.None);

        float[] mixed = SeparationFixture.ReadWav(f.Files[output]);
        Assert.Equal(6, mixed.Length);
        Assert.Equal(0.2f, mixed[0], 5);   // 0.1 + 0.2×0.5
        Assert.Equal(0.1f, mixed[4], 5);   // 2つ目だけ残る
        Assert.Equal(2, f.Decoders.Count); // 音量 0 のパートは開かない
        Assert.All(f.Decoders, d => Assert.True(((MemoryWavDecoder)d).Disposed));
    }

    [Fact]
    public void すべて音量0なら書き出さない()
    {
        var f = WithStems(out var files);
        using var service = new StemSeparationService(f.Deps);
        string output = Path.Combine(Out, "mix.wav");

        Assert.Throws<InvalidOperationException>(() => service.ExportMix(files, [0f, 0f, 0f], output, CancellationToken.None));
        Assert.False(f.Files.ContainsKey(output));
        Assert.Contains(output, f.Deleted);
    }

    [Fact]
    public void 書き出しを中止したら消す()
    {
        var f = WithStems(out var files);
        using var service = new StemSeparationService(f.Deps);
        string output = Path.Combine(Out, "mix.wav");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => service.ExportMix(files, [1f, 1f, 1f], output, cts.Token));
        Assert.False(f.Files.ContainsKey(output));
    }

    [Fact]
    public void 書き出しの引数の誤り()
    {
        var f = WithStems(out var files);
        using var service = new StemSeparationService(f.Deps);

        Assert.Throws<ArgumentException>(() => service.ExportMix(files, [1f], "x.wav", CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => service.ExportMix(null!, [1f], "x.wav", CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => service.ExportMix(files, null!, "x.wav", CancellationToken.None));
        Assert.Throws<ArgumentException>(() => service.ExportMix(files, [1f, 1f, 1f], " ", CancellationToken.None));
    }
}
