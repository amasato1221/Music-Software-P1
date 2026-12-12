using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.SoundFonts;
using static MusicSoftware.Audio.Tests.SoundFonts.TaskWait;

namespace MusicSoftware.Audio.Tests.SoundFonts;

/// <summary>テスト用の小道具。</summary>
internal static class TaskWait
{
    /// <summary>決めた時間（ミリ秒）までに終わったか（終わらなくても待ち続けない）。</summary>
    public static async Task<bool> Completes(Task task, int milliseconds) =>
        await Task.WhenAny(task, Task.Delay(milliseconds)) == task;

    /// <summary>
    /// 処理を専用のスレッドで呼び、呼び出しそのものにかかった時間を返す（30秒で終わらなければ TimeSpan.MaxValue）。
    /// スレッドプールに頼むと、CI の PC が混んでいるときに始まるまでの待ちまで数えてしまうため、専用のスレッドを使う。
    /// </summary>
    public static TimeSpan CallDuration(Action action)
    {
        TimeSpan elapsed = TimeSpan.MaxValue;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                action();
                elapsed = watch.Elapsed;
            }
            catch (Exception ex)
            {
                error = ex;
            }
        })
        {
            IsBackground = true,
        };
        thread.Start();
        bool finished = thread.Join(TimeSpan.FromSeconds(30));
        if (error is not null)
        {
            throw new InvalidOperationException("呼び出した処理が例外を出しました。", error);
        }

        return finished ? elapsed : TimeSpan.MaxValue;
    }
}

/// <summary>GM 音色名（GmPresets・GmPreset）のテスト。</summary>
public class GmPresetsTests
{
    [Fact]
    public void 楽器の音色名は128種類で重複しない()
    {
        string[] names = Enumerable.Range(0, 128).Select(GmPresets.MelodicName).ToArray();
        Assert.Equal(128, names.Distinct().Count());
        Assert.Equal("GM: アコースティックピアノ", names[0]);
        Assert.Equal("GM: エレキベース(指)", names[33]);
        Assert.Equal("GM: 銃声", names[127]);
        Assert.Equal("GM: アコースティックピアノ", GmPresets.DefaultPreset);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(128)]
    public void 範囲外の番号は例外(int number)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GmPresets.MelodicName(number));
        Assert.Throws<ArgumentOutOfRangeException>(() => GmPresets.DrumKitName(number));
    }

    [Fact]
    public void ドラムキット名_決まった名前と番号だけの名前()
    {
        Assert.Equal("GMドラム: スタンダード", GmPresets.DrumKitName(0));
        Assert.Equal("GMドラム: TR-808/909", GmPresets.DrumKitName(25));
        Assert.Equal("GMドラム: キット5", GmPresets.DrumKitName(5));
    }

    [Theory]
    [InlineData("GM: アコースティックピアノ", false, 0)]
    [InlineData("GM: 銃声", false, 127)]
    [InlineData("GMドラム: スタンダード", true, 0)]
    [InlineData("GMドラム: CM-64/32L", true, 127)]
    [InlineData("GMドラム: キット5", true, 5)]
    [InlineData("GMドラム: キット126", true, 126)]
    public void 音色名を番号に変換できる(string name, bool drum, int number)
    {
        Assert.True(GmPresets.TryParse(name, out GmPreset preset));
        Assert.Equal(new GmPreset(drum, number), preset);
        Assert.Equal(name, preset.Name);
        Assert.True(GmPresets.IsGmPreset(name));
        Assert.Equal(drum, GmPresets.IsDrumKit(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("シンセベース")]
    [InlineData("GM: 存在しない楽器")]
    [InlineData("GM:アコースティックピアノ")]
    [InlineData("ドラム: スタンダード")]
    [InlineData("GMドラム: 存在しない")]
    [InlineData("GMドラム: キット0")]
    [InlineData("GMドラム: キット05")]
    [InlineData("GMドラム: キット128")]
    [InlineData("GMドラム: キット-1")]
    [InlineData("GMドラム: キット")]
    [InlineData("GMドラム: キットx")]
    [InlineData("GMドラム: キット99999999999")]
    public void GMでない名前は変換しない(string? name)
    {
        Assert.False(GmPresets.TryParse(name, out GmPreset preset));
        Assert.Equal(default, preset);
        Assert.False(GmPresets.IsGmPreset(name));
        Assert.False(GmPresets.IsDrumKit(name));
    }
}

/// <summary>SoundFontBank（音色の一覧と読み込み）のテスト。</summary>
public sealed class SoundFontBankTests : IDisposable
{
    private readonly List<string> _files = new();

    public void Dispose()
    {
        foreach (string f in _files)
        {
            File.Delete(f);
        }
    }

    private string Temp(byte[] data)
    {
        string path = TestSoundFont.WriteTemp(data);
        _files.Add(path);
        return path;
    }

    [Fact]
    public void 作成_パスが空なら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SoundFontBank(null!));
        Assert.Throws<ArgumentException>(() => new SoundFontBank(string.Empty));
    }

    [Fact]
    public void 一覧はバンク0と128だけを楽器_ドラムの順に番号順で重複なく並べる()
    {
        string path = Temp(TestSoundFont.Build(
            (128, 0, "Standard"),
            (0, 33, "Fingered Bass"),
            (0, 0, "Piano"),
            (8, 4, "Variation"),     // バンク0・128 以外は出さない
            (0, 200, "Out of range"), // 番号が128以上は出さない
            (128, 200, "Out kit"),
            (0, 0, "Piano dup")));    // 同じ番号は1つにまとめる
        var bank = new SoundFontBank(path);

        Assert.Equal(new[] { new GmPreset(false, 0), new GmPreset(false, 33), new GmPreset(true, 0) }, bank.Presets);
        Assert.Equal(new[] { "GM: アコースティックピアノ", "GM: エレキベース(指)", "GMドラム: スタンダード" }, bank.PresetNames);
        Assert.True(bank.IsAvailable);
        Assert.Null(bank.LastError);
        Assert.Equal(path, bank.FilePath);
        Assert.True(bank.Contains("GM: エレキベース(指)"));
        Assert.False(bank.Contains("GM: チェロ"));
        Assert.False(bank.Contains(null));
    }

    [Fact]
    public void ファイルが無ければ一覧は空で理由が残る()
    {
        var bank = new SoundFontBank(Path.Combine(Path.GetTempPath(), $"none-{Guid.NewGuid():N}.sf2"));
        Assert.Empty(bank.Presets);
        Assert.Empty(bank.PresetNames);
        Assert.False(bank.IsAvailable);
        Assert.NotNull(bank.LastError);
        Assert.Null(bank.GetSoundFont());
    }

    [Fact]
    public void 波形の読み込みは1回だけで同じものを返す()
    {
        var bank = new SoundFontBank(Temp(TestSoundFont.Build((0, 0, "Piano"))));
        var first = bank.GetSoundFont();
        Assert.NotNull(first);
        Assert.Same(first, bank.GetSoundFont());
    }

    [Fact]
    public void 見出しは読めても中身が壊れていれば波形は読めない()
    {
        // pdta に phdr だけがある（MeltySynth は他の表が無いと読めない）
        byte[] phdr = new byte[38 * 2];
        System.Text.Encoding.ASCII.GetBytes("Piano").CopyTo(phdr, 0);
        byte[] data = TestSoundFont.Riff("sfbk", TestSoundFont.List("pdta", TestSoundFont.Chunk("phdr", phdr)));
        var bank = new SoundFontBank(Temp(data));
        Assert.True(bank.IsAvailable);
        Assert.Null(bank.GetSoundFont());
        Assert.NotNull(bank.LastError);
        Assert.Null(bank.GetSoundFont());
    }

    [Fact]
    public void 見出し_他のチャンクや奇数の大きさを読み飛ばす()
    {
        byte[] phdr = new byte[38 * 2];
        System.Text.Encoding.ASCII.GetBytes("Exactly20CharsName!!").CopyTo(phdr, 0); // 終わりの 0 が無い名前
        phdr[20] = 5;
        byte[] data = TestSoundFont.Riff("sfbk",
            TestSoundFont.Chunk("junk", new byte[3]),                 // LIST 以外（奇数の大きさ）
            TestSoundFont.List("INFO", TestSoundFont.Chunk("ifil", new byte[4])), // pdta 以外の LIST
            TestSoundFont.List("pdta", TestSoundFont.Chunk("pbag", new byte[5]), TestSoundFont.Chunk("phdr", phdr)));
        var headers = SoundFontBank.ReadPresetHeaders(new MemoryStream(data));
        Assert.Equal(new[] { new SoundFontPresetHeader(0, 5, "Exactly20CharsName!!") }, headers);
    }

    [Fact]
    public void 見出し_ストリームがnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => SoundFontBank.ReadPresetHeaders(null!));
    }

    public static TheoryData<byte[]> BrokenFiles()
    {
        byte[] phdr = new byte[38 * 3];
        byte[] full = TestSoundFont.Riff("sfbk", TestSoundFont.List("pdta", TestSoundFont.Chunk("phdr", phdr)));
        return new TheoryData<byte[]>
        {
            Array.Empty<byte>(),                                                                      // 空
            new byte[] { (byte)'R', (byte)'I' },                                                      // ID の途中で切れる
            TestSoundFont.Chunk("RIFX", System.Text.Encoding.ASCII.GetBytes("sfbk")),                 // RIFF でない
            TestSoundFont.Riff("WAVE"),                                                               // sfbk でない
            TestSoundFont.Riff("sfbk", TestSoundFont.List("sdta")),                                   // pdta が無い
            TestSoundFont.Riff("sfbk", TestSoundFont.Chunk("LIST", new byte[2])),                     // LIST が小さすぎる（種類が無い）
            TestSoundFont.Riff("sfbk", TestSoundFont.List("pdta", TestSoundFont.Chunk("pbag", new byte[4]))), // phdr が無い
            full[..(full.Length - 40)],                                                               // 見出しの途中で切れる
        };
    }

    [Theory]
    [MemberData(nameof(BrokenFiles))]
    public void 見出し_壊れたファイルは形式の例外(byte[] data)
    {
        Assert.Throws<InvalidDataException>(() => SoundFontBank.ReadPresetHeaders(new MemoryStream(data)));
    }

    public static TheoryData<Exception, bool> ReadErrors() => new()
    {
        { new IOException(), true },
        { new FileNotFoundException(), true },
        { new InvalidDataException(), true },
        { new UnauthorizedAccessException(), true },
        { new NotSupportedException(), true },
        { new ArgumentException(), true },
        { new InvalidOperationException(), false },
    };

    [Theory]
    [MemberData(nameof(ReadErrors))]
    public void 読み込み失敗として扱う例外の種類(Exception ex, bool expected)
    {
        Assert.Equal(expected, SoundFontBank.IsReadError(ex));
    }

    [Fact]
    public void 壊れたファイルの一覧は空で理由が残る()
    {
        var bank = new SoundFontBank(Temp(TestSoundFont.Riff("WAVE")));
        Assert.False(bank.IsAvailable);
        Assert.NotNull(bank.LastError);
    }

    [Fact]
    public void 作成_読み込む処理がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SoundFontBank("a.sf2", null!));
    }

    [Fact]
    public async Task 裏で読み込む_読み込み中は待たずにnull_終われば使える_知らせは始まりと終わりの1回ずつ()
    {
        string path = Temp(TestSoundFont.Build((0, 0, "Piano")));
        using var gate = new ManualResetEventSlim(false);
        int loads = 0;
        var bank = new SoundFontBank(path, p =>
        {
            Interlocked.Increment(ref loads);
            gate.Wait(TimeSpan.FromSeconds(10));
            return new MeltySynth.SoundFont(p);
        });
        var events = new List<string>();
        bank.LoadStarted += (_, _) => { lock (events) { events.Add("始め"); } };
        bank.LoadFinished += (_, _) => { lock (events) { events.Add("終わり"); } };

        // 読み込み前：読み込み中でも読み込み済みでもない（IsLoading の _loadTask が null の側）
        Assert.False(bank.IsLoading);
        Assert.False(bank.IsLoaded);
        Assert.Null(bank.TryGetSoundFont());

        Task<MeltySynth.SoundFont?> task = bank.LoadAsync();
        Assert.Same(task, bank.LoadAsync()); // 2回目は同じ処理

        // 読み込み中：待たずに null が返る
        Assert.True(bank.IsLoading);
        Assert.False(bank.IsLoaded);
        Assert.Null(bank.TryGetSoundFont());
        Assert.False(task.IsCompleted);

        gate.Set();
        Assert.True(await Completes(task, 10000));

        // 読み込み後
        Assert.NotNull(await task);
        Assert.False(bank.IsLoading);
        Assert.True(bank.IsLoaded);
        Assert.Same(await task, bank.TryGetSoundFont());
        Assert.Same(await task, bank.GetSoundFont());
        Assert.Equal(1, loads);
        lock (events)
        {
            Assert.Equal(new[] { "始め", "終わり" }, events);
        }
    }

    [Fact]
    public async Task 読み込み中にGetSoundFontを呼ぶと終わるまで待って同じものを返す()
    {
        string path = Temp(TestSoundFont.Build((0, 0, "Piano")));
        using var gate = new ManualResetEventSlim(false);
        var bank = new SoundFontBank(path, p =>
        {
            gate.Wait(TimeSpan.FromSeconds(10));
            return new MeltySynth.SoundFont(p);
        });
        Task<MeltySynth.SoundFont?> task = bank.LoadAsync();
        Task<MeltySynth.SoundFont?> waiting = Task.Run(bank.GetSoundFont);
        Assert.False(await Completes(waiting, 100)); // まだ終わらない
        gate.Set();
        Assert.True(await Completes(waiting, 10000));
        Assert.Same(await task, await waiting);
    }

    [Fact]
    public void 読めなかったときは理由が残り_終わりの知らせはその理由()
    {
        var bank = new SoundFontBank("broken.sf2", _ => throw new IOException("読めない"));
        var messages = new List<string>();
        bank.ReportLoadingTo(m => { lock (messages) { messages.Add(m); } });

        Assert.Null(bank.GetSoundFont());
        Assert.False(bank.IsLoaded); // 終わっているが SoundFont が無い側
        Assert.False(bank.IsLoading);
        Assert.Null(bank.TryGetSoundFont());
        Assert.Equal("読めない", bank.LastError);
        lock (messages)
        {
            Assert.Equal(new[] { SoundFontBank.LoadingMessage, "生楽器の音源を読み込めませんでした: 読めない" }, messages);
        }

        // 読み直さない
        Assert.True(bank.LoadAsync().IsCompleted);
    }

    [Fact]
    public void 読み込めたときの知らせは読み込み中と読み込みました()
    {
        var bank = new SoundFontBank(Temp(TestSoundFont.Build((0, 0, "Piano"))));
        var messages = new List<string>();
        bank.ReportLoadingTo(m => { lock (messages) { messages.Add(m); } });
        Assert.NotNull(bank.GetSoundFont());
        lock (messages)
        {
            Assert.Equal(new[] { SoundFontBank.LoadingMessage, SoundFontBank.LoadedMessage }, messages);
        }
    }

    [Fact]
    public void 終わりの文_読み込み前で理由が無ければ原因不明()
    {
        var bank = new SoundFontBank("a.sf2", _ => throw new IOException());
        Assert.Equal("生楽器の音源を読み込めませんでした: 原因不明", bank.LoadResultMessage());
    }

    [Fact]
    public void 知らせ先がnullなら例外()
    {
        var bank = new SoundFontBank("a.sf2");
        Assert.Throws<ArgumentNullException>(() => bank.ReportLoadingTo(null!));
    }

    [Fact]
    public void 読み込み失敗として扱わない例外はそのまま伝わり_終わりの知らせは出さない()
    {
        var bank = new SoundFontBank("a.sf2", _ => throw new InvalidOperationException("想定外"));
        int finished = 0;
        bank.LoadFinished += (_, _) => finished++;
        Assert.Throws<InvalidOperationException>(() => bank.GetSoundFont());
        Assert.Equal(0, finished);
        Assert.False(bank.IsLoaded);
        Assert.Null(bank.LastError);
    }

    [Fact]
    public void 始まりの知らせが例外でも読み込みは始まる()
    {
        var bank = new SoundFontBank(Temp(TestSoundFont.Build((0, 0, "Piano"))));
        bank.LoadStarted += (_, _) => throw new InvalidOperationException("知らせ失敗");
        Assert.Throws<InvalidOperationException>(() => { _ = bank.LoadAsync(); });
        Assert.NotNull(bank.GetSoundFont()); // 始めた処理が終わるのを待てる
        Assert.True(bank.IsLoaded);
    }

    [Fact]
    public async Task 知らせ先が無くても読み込める()
    {
        var bank = new SoundFontBank(Temp(TestSoundFont.Build((0, 0, "Piano"))));
        Assert.NotNull(await bank.LoadAsync());
    }
}

/// <summary>SoundFontSynthesizer・SoundFontSynthesizerFactory のテスト。</summary>
public sealed class SoundFontSynthesizerTests : IDisposable
{
    private readonly string _path;
    private readonly SoundFontBank _bank;

    public SoundFontSynthesizerTests()
    {
        _path = TestSoundFont.WriteTemp(TestSoundFont.Build((0, 0, "Piano"), (0, 33, "Bass"), (128, 0, "Standard")));

        // 波形は裏で読むため、鳴ることを確かめるテストでは先に読み込みを終えておく
        _bank = new SoundFontBank(_path);
        Assert.NotNull(_bank.GetSoundFont());
    }

    /// <summary>まだ波形を読んでいない音源（読み込み前のふるまいを確かめる用）。</summary>
    private SoundFontBank Unloaded() => new(_path);

    public void Dispose() => File.Delete(_path);

    private static float Peak(SoundFontSynthesizer synth, int frames = 4800)
    {
        var buffer = new float[frames * 2];
        Assert.Equal(buffer.Length, synth.Read(buffer));
        return buffer.Max(Math.Abs);
    }

    [Fact]
    public void 作成_音源がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SoundFontSynthesizer(null!));
        Assert.Throws<ArgumentNullException>(() => new SoundFontSynthesizerFactory(null!));
    }

    [Fact]
    public void 作成_音色を指定しなければ最初の音色で_波形はまだ読まない()
    {
        SoundFontBank bank = Unloaded();
        using var synth = new SoundFontSynthesizer(bank);
        Assert.Equal("GM: アコースティックピアノ", synth.PresetName);
        Assert.False(synth.IsLoaded);
        Assert.False(bank.IsLoading); // 音色一覧を調べるために作るだけでは読み込みを始めない
        Assert.Equal(bank.PresetNames, synth.PresetNames);
        Assert.Equal(0f, Peak(synth));
        Assert.False(bank.IsLoading); // Read でも読み込みは始めない
    }

    [Fact]
    public void 作成_音色を指定しなければ_読み込み済みの音源でも最初の操作までは準備しない()
    {
        using var synth = new SoundFontSynthesizer(_bank);
        Assert.False(synth.IsLoaded);
        Assert.Equal(48000, synth.WaveFormat.SampleRate);
        Assert.Equal(2, synth.WaveFormat.Channels);
        Assert.Equal(_bank.PresetNames, synth.PresetNames);
        Assert.Equal(0f, Peak(synth));
    }

    [Fact]
    public void 作成_音源に無い音色名なら最初の音色のまま()
    {
        SoundFontBank bank = Unloaded();
        using var synth = new SoundFontSynthesizer(bank, "GM: チェロ");
        Assert.Equal("GM: アコースティックピアノ", synth.PresetName);
        Assert.False(synth.IsLoaded);
        Assert.False(bank.IsLoading);
    }

    [Fact]
    public async Task 作成_音色を指定すると裏で読み込みを始める()
    {
        SoundFontBank bank = Unloaded();
        using var synth = new SoundFontSynthesizer(bank, "GM: エレキベース(指)");
        Assert.True(bank.IsLoading || bank.IsLoaded);
        Assert.NotNull(await bank.LoadAsync());
        synth.NoteOn(57, 1f);
        Assert.True(synth.IsLoaded);
        Assert.True(Peak(synth) > 0.01f);
    }

    [Fact]
    public void 作成_読み込み済みの音源で音色を指定するとすぐ鳴らせる()
    {
        using var synth = new SoundFontSynthesizer(_bank, "GM: エレキベース(指)");
        Assert.Equal("GM: エレキベース(指)", synth.PresetName);
        Assert.True(synth.IsLoaded);
        Assert.Equal(SoundFontSynthesizer.MelodicChannel, synth.ActiveChannel);
        synth.NoteOn(57, 1f);
        Assert.True(Peak(synth) > 0.01f);
    }

    [Fact]
    public void 空の音源では既定の名前で無音()
    {
        var bank = new SoundFontBank(Path.Combine(Path.GetTempPath(), $"none-{Guid.NewGuid():N}.sf2"));
        using var synth = new SoundFontSynthesizer(bank);
        Assert.Equal(GmPresets.DefaultPreset, synth.PresetName);
        synth.NoteOn(60, 1f); // 波形が読めないので何もしない
        Assert.False(synth.IsLoaded);
        Assert.Equal(0f, Peak(synth));
    }

    [Fact]
    public async Task 最初のNoteOnで裏の読み込みを始め_その音は鳴らさない()
    {
        SoundFontBank bank = Unloaded();
        using var synth = new SoundFontSynthesizer(bank);
        synth.NoteOn(69, 0.8f);
        Assert.True(bank.IsLoading || bank.IsLoaded);
        Assert.NotNull(await bank.LoadAsync());
        Assert.False(synth.IsLoaded);
        Assert.Equal(0f, Peak(synth)); // 読み込み中に来た音は鳴らない
        Assert.True(synth.IsLoaded);    // 読み込みが終わった後の Read で準備する
        synth.NoteOn(69, 0.8f);
        Assert.True(Peak(synth) > 0.01f);
    }

    [Fact]
    public async Task 読み込み中のNoteOnは待たずに戻り_音を作る処理も止まらない()
    {
        using var gate = new ManualResetEventSlim(false);
        var bank = new SoundFontBank(_path, p =>
        {
            gate.Wait(TimeSpan.FromSeconds(10));
            return new MeltySynth.SoundFont(p);
        });
        using var synth = new SoundFontSynthesizer(bank, "GM: エレキベース(指)");
        try
        {
            Assert.True(bank.IsLoading);

            // 読み込みが終わらないままでも、NoteOn と Read はすぐ戻る（以前はここで読み込みを待っていた）
            // 待ってしまうと読み込み処理の待ち（10秒）まで止まるので、5秒未満なら待っていない
            Assert.True(CallDuration(() => synth.NoteOn(57, 1f)) < TimeSpan.FromSeconds(5));
            Assert.True(CallDuration(() => Peak(synth)) < TimeSpan.FromSeconds(5));
            Assert.False(synth.IsLoaded);
            Assert.Equal(0f, Peak(synth));
        }
        finally
        {
            gate.Set();
        }

        Assert.NotNull(await bank.LoadAsync());
        synth.NoteOn(57, 1f);
        Assert.True(synth.IsLoaded);
        Assert.Equal("GM: エレキベース(指)", synth.PresetName);
        Assert.True(Peak(synth) > 0.01f);
    }

    [Fact]
    public void NoteOnで音が出る_NoteOffとAllNotesOffで止まる()
    {
        using var synth = new SoundFontSynthesizer(_bank);
        synth.NoteOn(69, 0.8f);
        Assert.True(synth.IsLoaded);
        Assert.True(Peak(synth) > 0.01f);
        synth.NoteOff(69);
        Peak(synth, 48000); // リリースが終わるまで進める
        Assert.True(Peak(synth) < 0.001f);

        synth.NoteOn(60, 0f); // 強さ0でも最低1で鳴る
        synth.NoteOn(64, 2f); // 1を超える強さは1にする
        Assert.True(Peak(synth) > 0.01f);
        synth.AllNotesOff();
        Peak(synth, 48000);
        Assert.True(Peak(synth) < 0.001f);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(128)]
    public void 範囲外のノート番号は無視する(int note)
    {
        SoundFontBank bank = Unloaded();
        using (var unloaded = new SoundFontSynthesizer(bank))
        {
            unloaded.NoteOn(note, 1f);
            Assert.False(bank.IsLoading); // 読み込みも始めない
        }

        using var synth = new SoundFontSynthesizer(_bank);
        synth.NoteOn(note, 1f);
        Assert.False(synth.IsLoaded);
        synth.NoteOn(60, 1f);
        synth.NoteOff(note); // 止まらない
        Assert.True(Peak(synth) > 0.01f);
    }

    [Fact]
    public void 読み込み前の操作は何もしない()
    {
        SoundFontBank bank = Unloaded();
        using var synth = new SoundFontSynthesizer(bank);
        synth.NoteOff(60);
        synth.AllNotesOff();
        synth.SetPitchBend(2f);
        synth.SetControl(7, 0.5f);
        Assert.False(synth.IsLoaded);
        Assert.False(bank.IsLoading);
    }

    [Theory]
    [InlineData(-24f)]
    [InlineData(-12f)]
    [InlineData(0f)]
    [InlineData(5.5f)]
    [InlineData(24f)]
    public void ピッチベンドは幅の中に収めて送る(float semitones)
    {
        using var synth = new SoundFontSynthesizer(_bank);
        synth.NoteOn(69, 1f);
        synth.SetPitchBend(semitones);
        Assert.True(Peak(synth) > 0.01f);
    }

    [Fact]
    public void コントロールチェンジ_音量0で無音になり範囲外の番号は無視する()
    {
        using var synth = new SoundFontSynthesizer(_bank);
        synth.NoteOn(69, 1f);
        synth.SetControl(-1, 0f);
        synth.SetControl(128, 0f);
        Assert.True(Peak(synth) > 0.01f);
        synth.SetControl(7, -1f); // 0に収める
        Peak(synth, 48000); // 音量の変化と残響が落ち着くまで進める
        Assert.True(Peak(synth) < 0.001f);
        synth.SetControl(7, 2f); // 1に収める
        Assert.True(Peak(synth) > 0.01f);
    }

    [Fact]
    public void ドラムキットは10チャンネルで鳴る()
    {
        using var synth = new SoundFontSynthesizer(_bank);
        synth.LoadPreset("GMドラム: スタンダード");
        Assert.Equal("GMドラム: スタンダード", synth.PresetName);
        Assert.Equal(SoundFontSynthesizer.DrumChannel, synth.ActiveChannel);
        Assert.True(synth.IsLoaded);
        synth.NoteOn(36, 1f);
        Assert.True(Peak(synth) > 0.01f);

        // 楽器に戻すと、ドラムの音は止めて1チャンネルで鳴らす
        synth.LoadPreset("GM: アコースティックピアノ");
        Assert.Equal(SoundFontSynthesizer.MelodicChannel, synth.ActiveChannel);
        Peak(synth, 48000);
        Assert.True(Peak(synth) < 0.001f);
    }

    [Fact]
    public void 音源に無い音色やGMでない名前は読み込まない()
    {
        SoundFontBank bank = Unloaded();
        using var synth = new SoundFontSynthesizer(bank);
        synth.LoadPreset("GM: チェロ");
        synth.LoadPreset("シンセベース");
        Assert.Equal("GM: アコースティックピアノ", synth.PresetName);
        Assert.False(synth.IsLoaded);
        Assert.False(bank.IsLoading);
    }

    [Fact]
    public void 見出しはあるが波形が読めない音源では音色名だけ替わり無音()
    {
        byte[] phdr = new byte[38 * 2];
        System.Text.Encoding.ASCII.GetBytes("Piano").CopyTo(phdr, 0);
        phdr[20] = 33;
        string path = TestSoundFont.WriteTemp(TestSoundFont.Riff("sfbk", TestSoundFont.List("pdta", TestSoundFont.Chunk("phdr", phdr))));
        try
        {
            using var synth = new SoundFontSynthesizer(new SoundFontBank(path), "GM: エレキベース(指)");
            Assert.Equal("GM: エレキベース(指)", synth.PresetName);
            Assert.False(synth.IsLoaded);
            synth.NoteOn(60, 1f);
            Assert.Equal(0f, Peak(synth));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task 読み込み中に音色を替えると_読み込み後に替えた音色で鳴る()
    {
        using var gate = new ManualResetEventSlim(false);
        var bank = new SoundFontBank(_path, p =>
        {
            gate.Wait(TimeSpan.FromSeconds(10));
            return new MeltySynth.SoundFont(p);
        });
        using var synth = new SoundFontSynthesizer(bank, "GM: アコースティックピアノ");
        synth.LoadPreset("GMドラム: スタンダード");
        Assert.False(synth.IsLoaded);
        gate.Set();
        Assert.NotNull(await bank.LoadAsync());
        synth.NoteOn(36, 1f);
        Assert.Equal(SoundFontSynthesizer.DrumChannel, synth.ActiveChannel);
        Assert.True(Peak(synth) > 0.01f);
    }

    [Fact]
    public async Task 片付けた後は読み込みが終わっても準備しない()
    {
        SoundFontBank bank = Unloaded();
        var synth = new SoundFontSynthesizer(bank, "GM: アコースティックピアノ");
        synth.Dispose();
        Assert.NotNull(await bank.LoadAsync());
        Assert.Equal(0f, Peak(synth));
        Assert.False(synth.IsLoaded);
    }

    [Fact]
    public void 読み込み済みで別の音色に替えられる()
    {
        using var synth = new SoundFontSynthesizer(_bank, "GM: アコースティックピアノ");
        synth.LoadPreset("GM: エレキベース(指)");
        Assert.Equal("GM: エレキベース(指)", synth.PresetName);
    }

    [Fact]
    public void 片付けた後は無音で音色も替わらない()
    {
        var synth = new SoundFontSynthesizer(_bank, "GM: アコースティックピアノ");
        synth.NoteOn(69, 1f);
        synth.Dispose();
        Assert.False(synth.IsLoaded);
        Assert.Equal(0f, Peak(synth));
        synth.NoteOn(69, 1f);
        Assert.False(synth.IsLoaded);
        synth.LoadPreset("GM: エレキベース(指)");
        Assert.Equal("GM: アコースティックピアノ", synth.PresetName);
        synth.Dispose(); // 2回目も例外にならない
    }

    [Fact]
    public void 奇数の長さで読むと最後は無音で埋める()
    {
        using var synth = new SoundFontSynthesizer(_bank);
        synth.NoteOn(69, 1f);
        var buffer = new float[9601];
        Array.Fill(buffer, 9f);
        Assert.Equal(9601, synth.Read(buffer));
        Assert.Equal(0f, buffer[^1]);
        Assert.True(buffer[..^1].Max(Math.Abs) is > 0.01f and < 2f);

        // 2回目は前より短くても使い回す
        var small = new float[10];
        Assert.Equal(10, synth.Read(small));
    }

    [Fact]
    public void 作成元は指定した音色の楽器を作る()
    {
        var factory = new SoundFontSynthesizerFactory(_bank);
        Assert.Same(_bank, factory.Bank);
        using var synth = factory.Create("GMドラム: スタンダード");
        Assert.Equal("GMドラム: スタンダード", synth.PresetName);
        using var plain = factory.Create();
        Assert.Equal("GM: アコースティックピアノ", plain.PresetName);
    }

    [Fact]
    public void 作成元_音色を指定すると読み込みを始め_指定しなければ始めない()
    {
        var factory = new SoundFontSynthesizerFactory(Unloaded());
        using (ISynthesizer probe = factory.Create())
        {
            Assert.False(factory.Bank.IsLoading); // 音色一覧を調べるだけのときは読まない
            Assert.False(factory.Bank.IsLoaded);
        }

        using ISynthesizer synth = factory.Create("GM: エレキベース(指)");
        Assert.True(factory.Bank.IsLoading || factory.Bank.IsLoaded);
    }
}

/// <summary>同梱の音源ファイル（GeneralUser GS）が正しく使えるかの確認。</summary>
public class BundledSoundFontTests
{
    private static string BundledPath()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "MusicSoftware.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!, "src", "MusicSoftware.App", "Assets", "SoundFonts", "GeneralUser-GS.sf2");
    }

    [Fact]
    public void 同梱音源にGMの128音色とドラムキット13種があり_ピアノとドラムが鳴る()
    {
        var bank = new SoundFontBank(BundledPath());
        Assert.NotNull(bank.GetSoundFont());
        Assert.Equal(128, bank.Presets.Count(p => !p.IsDrumKit));
        Assert.Equal(13, bank.Presets.Count(p => p.IsDrumKit));

        using var piano = new SoundFontSynthesizer(bank, "GM: アコースティックピアノ");
        piano.NoteOn(60, 1f);
        var buffer = new float[9600];
        piano.Read(buffer);
        Assert.True(buffer.Max(Math.Abs) > 0.01f);

        using var drums = new SoundFontSynthesizer(bank, "GMドラム: スタンダード");
        drums.NoteOn(38, 1f);
        Array.Clear(buffer);
        drums.Read(buffer);
        Assert.True(buffer.Max(Math.Abs) > 0.01f);
    }
}
