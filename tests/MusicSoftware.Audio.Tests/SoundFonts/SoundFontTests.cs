using MusicSoftware.Audio.SoundFonts;

namespace MusicSoftware.Audio.Tests.SoundFonts;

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
}

/// <summary>SoundFontSynthesizer・SoundFontSynthesizerFactory のテスト。</summary>
public sealed class SoundFontSynthesizerTests : IDisposable
{
    private readonly string _path;
    private readonly SoundFontBank _bank;

    public SoundFontSynthesizerTests()
    {
        _path = TestSoundFont.WriteTemp(TestSoundFont.Build((0, 0, "Piano"), (0, 33, "Bass"), (128, 0, "Standard")));
        _bank = new SoundFontBank(_path);
    }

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
        using var synth = new SoundFontSynthesizer(_bank);
        Assert.Equal("GM: アコースティックピアノ", synth.PresetName);
        Assert.False(synth.IsLoaded);
        Assert.Equal(48000, synth.WaveFormat.SampleRate);
        Assert.Equal(2, synth.WaveFormat.Channels);
        Assert.Equal(_bank.PresetNames, synth.PresetNames);
        Assert.Equal(0f, Peak(synth));
    }

    [Fact]
    public void 作成_音源に無い音色名なら最初の音色のまま()
    {
        using var synth = new SoundFontSynthesizer(_bank, "GM: チェロ");
        Assert.Equal("GM: アコースティックピアノ", synth.PresetName);
        Assert.False(synth.IsLoaded);
    }

    [Fact]
    public void 作成_音色を指定すると読み込んで鳴らせる()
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
    public void 最初のNoteOnで読み込んで音が出る_NoteOffとAllNotesOffで止まる()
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
        using var synth = new SoundFontSynthesizer(_bank);
        synth.NoteOff(60);
        synth.AllNotesOff();
        synth.SetPitchBend(2f);
        synth.SetControl(7, 0.5f);
        Assert.False(synth.IsLoaded);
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
        using var synth = new SoundFontSynthesizer(_bank);
        synth.LoadPreset("GM: チェロ");
        synth.LoadPreset("シンセベース");
        Assert.Equal("GM: アコースティックピアノ", synth.PresetName);
        Assert.False(synth.IsLoaded);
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
