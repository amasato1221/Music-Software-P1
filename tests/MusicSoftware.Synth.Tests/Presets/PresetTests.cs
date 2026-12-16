using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;

namespace MusicSoftware.Synth.Tests.Presets;

/// <summary>プリセット（JSON 変換・初期プリセット・保管場所）のテスト。</summary>
public class PresetTests
{
    // ---- PatchSerializer ----

    [Fact]
    public void JSON_書いて読むと元に戻る()
    {
        var p = new SynthPatch { Osc1Waveform = OscWaveform.Noise, FilterCutoff = 432, ArpEnabled = true, VoiceMode = VoiceMode.Legato };
        string json = PatchSerializer.ToJson(p);
        Assert.Contains("\"version\": 2", json);
        Assert.Contains("\"Noise\"", json);
        SynthPatch? back = PatchSerializer.FromJson(json);
        Assert.NotNull(back);
        Assert.Equal(OscWaveform.Noise, back!.Osc1Waveform);
        Assert.Equal(432, back.FilterCutoff);
        Assert.True(back.ArpEnabled);
        Assert.Equal(VoiceMode.Legato, back.VoiceMode);
        Assert.Throws<ArgumentNullException>(() => PatchSerializer.ToJson(null!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ 壊れた")]
    [InlineData("[1, 2]")]
    [InlineData("123")]
    public void JSON_読めないものはnull(string? json)
    {
        Assert.Null(PatchSerializer.FromJson(json));
    }

    [Fact]
    public void JSON_読めない項目は既定値_知らない項目は無視_範囲外は丸める()
    {
        const string json = """
            {
              "version": 2,
              "FILTERCUTOFF": 99999,
              "osc1Waveform": "ないもの",
              "oscMix": "文字",
              "ampSustain": null,
              "lfoDepth": 0.5,
              "unknown": 1,
              "arpOctaves": 2
            }
            """;
        SynthPatch? p = PatchSerializer.FromJson(json);
        var d = new SynthPatch();
        Assert.NotNull(p);
        Assert.Equal(SynthPatch.CurrentVersion, p!.Version);
        Assert.Equal(20000, p.FilterCutoff);
        Assert.Equal(d.Osc1Waveform, p.Osc1Waveform);
        Assert.Equal(d.OscMix, p.OscMix);
        Assert.Equal(d.AmpSustain, p.AmpSustain);
        Assert.Equal(0.5, p.LfoDepth);
        Assert.Equal(2, p.ArpOctaves);
    }

    [Fact]
    public void JSON_null値は既定値のまま()
    {
        SynthPatch? p = PatchSerializer.FromJson("""{ "osc1Waveform": null }""");
        Assert.Equal(new SynthPatch().Osc1Waveform, p!.Osc1Waveform);
    }

    // ---- BuiltInPresets ----

    [Fact]
    public void 初期プリセット_すべて作れて_名前は重複しない()
    {
        Assert.True(BuiltInPresets.Names.Count >= 10);
        Assert.Equal(BuiltInPresets.DefaultName, BuiltInPresets.Names[0]);
        Assert.Equal(BuiltInPresets.Names.Count, BuiltInPresets.Names.Distinct().Count());
        foreach (string name in BuiltInPresets.Names)
        {
            Assert.NotNull(BuiltInPresets.Create(name));
            Assert.True(BuiltInPresets.Contains(name));
        }

        Assert.Contains(BuiltInPresets.Names, n => BuiltInPresets.Create(n)!.ArpEnabled);
        Assert.Null(BuiltInPresets.Create("ないもの"));
        Assert.False(BuiltInPresets.Contains("ないもの"));
    }

    [Fact]
    public void 初期プリセット_Issue176で足した15個がある()
    {
        // 初期設定＋もとの10個＋追加の15個（ベース・リード・パッド・鍵盤・効果音を3個ずつ）
        Assert.Equal(26, BuiltInPresets.Names.Count);
        string[] added =
        {
            "サブベース", "アシッドベース", "ワブルベース", "スクエアリード", "ソフトリード", "厚いリード",
            "暖かいパッド", "暗いパッド", "きらめくパッド", "エレピ", "クラビ", "ピコピコ鍵盤", "サイレン", "レーザー", "風の音",
        };
        Assert.Equal(added, BuiltInPresets.Names.Skip(11));

        // 中身（音の設定）がほかの初期プリセットと重ならない
        string[] json = BuiltInPresets.Names.Select(n => PatchSerializer.ToJson(BuiltInPresets.Create(n)!)).ToArray();
        Assert.Equal(json.Length, json.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void 初期プリセット_どれも音が出て数でない値やひどい音割れにならない()
    {
        foreach (string name in BuiltInPresets.Names)
        {
            using var engine = new SynthEngine();
            engine.SetPatch(BuiltInPresets.Create(name)!, name);
            engine.NoteOn(48, 1f);
            engine.NoteOn(60, 1f);
            engine.NoteOn(64, 1f);
            var buffer = new float[SynthEngine.SampleRate * 2]; // 1秒（ステレオ）
            float peak = 0;
            for (int i = 0; i < 2; i++)
            {
                engine.Read(buffer);
                Assert.All(buffer, v => Assert.True(float.IsFinite(v), name));
                peak = Math.Max(peak, buffer.Max(Math.Abs));
            }

            Assert.True(peak > 0.01f, $"{name}: 音が出ません（最大 {peak}）");
            Assert.True(peak < 4f, $"{name}: 大きすぎます（最大 {peak}）");
        }
    }

    [Fact]
    public void 初期プリセット_毎回新しいインスタンス()
    {
        SynthPatch a = BuiltInPresets.Create(BuiltInPresets.DefaultName)!;
        a.FilterCutoff = 1;
        Assert.NotEqual(1, BuiltInPresets.Create(BuiltInPresets.DefaultName)!.FilterCutoff);
    }

    // ---- PresetRepository（名前） ----

    [Theory]
    [InlineData("  ベース  ", "ベース")]
    [InlineData("a", "a")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    [InlineData("a/b", null)]
    [InlineData("a\\b", null)]
    [InlineData("a:b", null)]
    [InlineData("a*b", null)]
    [InlineData("a?b", null)]
    [InlineData("a\"b", null)]
    [InlineData("a<b", null)]
    [InlineData("a>b", null)]
    [InlineData("a|b", null)]
    [InlineData(".hidden", null)]
    public void 名前の整え方(string? input, string? expected)
    {
        Assert.Equal(expected, PresetRepository.NormalizeName(input));
    }

    [Fact]
    public void 名前_長さの上限()
    {
        Assert.NotNull(PresetRepository.NormalizeName(new string('あ', PresetRepository.MaxNameLength)));
        Assert.Null(PresetRepository.NormalizeName(new string('あ', PresetRepository.MaxNameLength + 1)));
    }

    // ---- PresetRepository（実際のファイル） ----

    [Fact]
    public void 作成_フォルダが空なら例外()
    {
        Assert.Throws<ArgumentException>(() => new PresetRepository(" "));
    }

    [Fact]
    public void 実ファイル_保存_一覧_読み込み_上書き_削除()
    {
        using var dir = new TempDirectory();
        var repo = new PresetRepository(dir.Path);
        Assert.Equal(dir.Path, repo.Directory);
        Assert.Equal(BuiltInPresets.Names, repo.Names);    // フォルダがまだない

        var p = new SynthPatch { FilterCutoff = 500 };
        Assert.Equal(PresetSaveResult.Saved, repo.Save(" わたしの音 ", p, overwrite: false));
        Assert.True(File.Exists(Path.Combine(dir.Path, "わたしの音.json")));
        Assert.Equal("わたしの音", repo.Names[^1]);
        Assert.Equal(500, repo.Find("わたしの音")!.FilterCutoff);

        Assert.Equal(PresetSaveResult.AlreadyExists, repo.Save("わたしの音", p, overwrite: false));
        p.FilterCutoff = 700;
        Assert.Equal(PresetSaveResult.Saved, repo.Save("わたしの音", p, overwrite: true));
        Assert.Equal(700, repo.Find("わたしの音")!.FilterCutoff);

        Assert.True(repo.Delete("わたしの音"));
        Assert.DoesNotContain("わたしの音", repo.Names);
        Assert.False(repo.Delete("わたしの音"));           // もうない
    }

    [Fact]
    public void 実ファイル_初期プリセットと同じ名前や使えない名前のファイルは一覧に出さない_利用者のものは名前順()
    {
        using var dir = new TempDirectory();
        Directory.CreateDirectory(dir.Path);
        File.WriteAllText(Path.Combine(dir.Path, BuiltInPresets.DefaultName + ".json"), "{}");
        File.WriteAllText(Path.Combine(dir.Path, ".隠し.json"), "{}");
        File.WriteAllText(Path.Combine(dir.Path, "い.json"), "{}");
        File.WriteAllText(Path.Combine(dir.Path, "あ.json"), "{}");
        File.WriteAllText(Path.Combine(dir.Path, "対象外.txt"), "{}");
        var repo = new PresetRepository(dir.Path);
        Assert.Equal(BuiltInPresets.Names.Concat(new[] { "あ", "い" }), repo.Names);
    }

    [Fact]
    public void 読み込み_初期プリセット_ない名前_使えない名前_壊れたファイル()
    {
        using var dir = new TempDirectory();
        var logger = new FakeLogger();
        var repo = new PresetRepository(dir.Path, logger);
        Assert.NotNull(repo.Find("ストリングス"));
        Assert.Null(repo.Find("ないもの"));
        Assert.Null(repo.Find("a/b"));
        Directory.CreateDirectory(dir.Path);
        File.WriteAllText(Path.Combine(dir.Path, "壊れ.json"), "{ 壊れ");
        Assert.Null(repo.Find("壊れ"));
        Assert.Contains(logger.Messages, m => m.StartsWith("W:") && m.Contains("壊れ"));
    }

    [Fact]
    public void 保存_使えない名前と初期プリセットの名前は保存しない()
    {
        using var dir = new TempDirectory();
        var repo = new PresetRepository(dir.Path);
        Assert.Equal(PresetSaveResult.InvalidName, repo.Save("", new SynthPatch(), false));
        Assert.Equal(PresetSaveResult.BuiltInName, repo.Save("パッド", new SynthPatch(), false));
        Assert.Throws<ArgumentNullException>(() => repo.Save("x", null!, false));
    }

    [Fact]
    public void 削除_初期プリセットと使えない名前は消さない()
    {
        using var dir = new TempDirectory();
        var repo = new PresetRepository(dir.Path);
        Assert.False(repo.Delete("パッド"));
        Assert.False(repo.Delete("a/b"));
    }

    // ---- PresetRepository（ファイル操作の失敗） ----

    private const string Dir = "/presets";

    private static string PathOf(string name) => Path.Combine(Dir, name + ".json");

    [Fact]
    public void 失敗_一覧が読めない_初期プリセットだけにして警告()
    {
        var fs = new FakeFileSystem { EnumerateError = new IOException("x") };
        var logger = new FakeLogger();
        var repo = new PresetRepository(Dir, logger, fs);
        Assert.Equal(BuiltInPresets.Names, repo.Names);
        Assert.Single(logger.Messages);

        fs.EnumerateError = new UnauthorizedAccessException("x");
        repo.Refresh();
        Assert.Equal(2, logger.Messages.Count);
    }

    [Fact]
    public void 失敗_ファイルが読めない_null()
    {
        var fs = new FakeFileSystem();
        fs.Files[PathOf("a")] = "{}";
        var logger = new FakeLogger();
        var repo = new PresetRepository(Dir, logger, fs);
        Assert.Contains("a", repo.Names);
        fs.ReadError = new IOException("x");
        Assert.Null(repo.Find("a"));
        fs.ReadError = new UnauthorizedAccessException("x");
        Assert.Null(repo.Find("a"));
        Assert.Equal(2, logger.Messages.Count);
    }

    [Fact]
    public void 失敗_書き込めない_Failed()
    {
        var fs = new FakeFileSystem { WriteError = new IOException("x") };
        var logger = new FakeLogger();
        var repo = new PresetRepository(Dir, logger, fs);
        Assert.Equal(PresetSaveResult.Failed, repo.Save("a", new SynthPatch(), false));
        fs.WriteError = new UnauthorizedAccessException("x");
        Assert.Equal(PresetSaveResult.Failed, repo.Save("a", new SynthPatch(), false));
        Assert.All(logger.Messages, m => Assert.StartsWith("E:", m));
    }

    [Fact]
    public void 失敗_削除できない_false()
    {
        var fs = new FakeFileSystem { DeleteError = new IOException("x") };
        fs.Files[PathOf("a")] = "{}";
        var logger = new FakeLogger();
        var repo = new PresetRepository(Dir, logger, fs);
        Assert.False(repo.Delete("a"));
        fs.DeleteError = new UnauthorizedAccessException("x");
        Assert.False(repo.Delete("a"));
        Assert.Contains("a", repo.Names);
        Assert.Equal(2, logger.Messages.Count);

        var silent = new PresetRepository(Dir, null, fs);   // ロガーなし
        Assert.False(silent.Delete("a"));
    }

    [Fact]
    public void ロガーなしでも失敗を処理できる()
    {
        var fs = new FakeFileSystem { EnumerateError = new IOException("x"), WriteError = new IOException("x"), ReadError = new IOException("x") };
        fs.Files[PathOf("a")] = "{ 壊れ";
        var repo = new PresetRepository(Dir, null, fs);
        Assert.Null(repo.Find("a"));
        Assert.Equal(PresetSaveResult.Failed, repo.Save("b", new SynthPatch(), false));
        fs.ReadError = null;
        Assert.Null(repo.Find("a"));
    }
}
