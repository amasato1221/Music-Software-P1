using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;

namespace MusicSoftware.Sampler.Tests.Kits;

/// <summary>KitRepository（キットの保存・読み込み・音色名）と SamplerKit のテスト。複合条件は仕様書 3.3 を参照。</summary>
public class KitRepositoryTests
{
    private static SamplerKit KitWith(int pad, SampleBuffer buffer, PadSettings? settings = null)
    {
        var pads = Enumerable.Repeat(KitPad.Empty, SamplerEngine.PadCount).ToArray();
        pads[pad] = new KitPad(buffer, settings ?? PadSettings.Default with { Name = "音" });
        return new SamplerKit(pads, SamplerPlayStyle.Keyboard, pad);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData(".", false)]
    [InlineData("..", false)]
    [InlineData("a/b", false)]
    [InlineData("a:b", false)]
    [InlineData("a?b", false)]
    [InlineData("a\0b", false)]
    [InlineData("ドラム", true)]
    [InlineData(" ドラム ", true)]
    public void 名前の判定(string? name, bool expected)
    {
        Assert.Equal(expected, KitRepository.IsValidName(name));
    }

    [Fact]
    public void 名前が長すぎるとだめ()
    {
        Assert.True(KitRepository.IsValidName(new string('a', KitRepository.MaxNameLength)));
        Assert.False(KitRepository.IsValidName(new string('a', KitRepository.MaxNameLength + 1)));
    }

    [Theory]
    [InlineData("サンプラー: ドラム (パッド)", true, "ドラム", SamplerPlayStyle.Pads)]
    [InlineData("サンプラー: ピアノ (鍵盤)", true, "ピアノ", SamplerPlayStyle.Keyboard)]
    [InlineData("サンプラー: ピアノ", false, "", SamplerPlayStyle.Pads)]
    [InlineData("サンプラー:  (パッド)", false, "", SamplerPlayStyle.Pads)]
    [InlineData("サンプラー: (パッド)", false, "", SamplerPlayStyle.Pads)]
    [InlineData("ピアノ", false, "", SamplerPlayStyle.Pads)]
    [InlineData(null, false, "", SamplerPlayStyle.Pads)]
    public void 音色名の分解(string? preset, bool ok, string kit, SamplerPlayStyle style)
    {
        Assert.Equal(ok, KitRepository.TryParsePresetName(preset, out string name, out SamplerPlayStyle s));
        if (ok)
        {
            Assert.Equal(kit, name);
            Assert.Equal(style, s);
        }
    }

    [Fact]
    public void 音色名の組み立て()
    {
        Assert.Equal("サンプラー: a (パッド)", KitRepository.ToPresetName("a", SamplerPlayStyle.Pads));
        Assert.Equal("サンプラー: a (鍵盤)", KitRepository.ToPresetName("a", SamplerPlayStyle.Keyboard));
    }

    [Fact]
    public void フォルダがなければ一覧は空()
    {
        using var dir = new TempDirectory();
        var repo = new KitRepository(dir.Path, new FakeLogger());
        Assert.Equal(dir.Path, repo.Root);
        Assert.Empty(repo.ListKits());
        Assert.Empty(repo.PresetNames);
        Assert.False(repo.Exists("x"));
        Assert.False(repo.Exists("a/b"));
        Assert.Null(repo.Load("x"));
        Assert.False(repo.Delete("x"));
        Assert.Null(repo.Find("サンプラー: x (パッド)"));
        Assert.Null(repo.Find("シンセの音色"));
    }

    [Fact]
    public void 保存して読み込む_設定と音が戻る()
    {
        using var dir = new TempDirectory();
        var logger = new FakeLogger();
        var repo = new KitRepository(dir.Path, logger);
        var settings = new PadSettings("キック", new SampleRegion(0.1, 0.9, 0.2, 0.8, true), 48, 0.5f, true, 10, 200);
        Assert.Equal(KitSaveResult.Saved, repo.Save(" ドラム ", KitWith(2, TestSamples.Ramp(100, 0.001f), settings)));

        Assert.Equal(new[] { "ドラム" }, repo.ListKits());
        Assert.Equal(new[] { "サンプラー: ドラム (パッド)", "サンプラー: ドラム (鍵盤)" }, repo.PresetNames);
        SamplerKit kit = repo.Load("ドラム")!;
        Assert.Equal(SamplerPlayStyle.Keyboard, kit.Style);
        Assert.Equal(2, kit.KeyboardPad);
        Assert.Null(kit.Pads[0].Buffer);
        Assert.Equal(100, kit.Pads[2].Buffer!.FrameCount);
        Assert.Equal(0.05f, kit.Pads[2].Buffer!.Get(50, 0), 4);
        Assert.Equal(settings, kit.Pads[2].Settings);

        // 2回目はキャッシュから同じものを返す
        Assert.Same(kit, repo.Load("ドラム"));
    }

    [Fact]
    public void 音色名から読むと鳴らし方が名前のものになる()
    {
        using var dir = new TempDirectory();
        var repo = new KitRepository(dir.Path, new FakeLogger());
        repo.Save("a", KitWith(0, TestSamples.Constant(10, 0.5f)));
        KitSounds sounds = repo.Find("サンプラー: a (パッド)")!;
        Assert.Equal(SamplerPlayStyle.Pads, sounds.Style);
        Assert.NotNull(sounds.Pads[0]);
        Assert.Null(sounds.Pads[1]);
    }

    [Fact]
    public void 上書き保存で空にしたパッドの音は消す()
    {
        using var dir = new TempDirectory();
        var repo = new KitRepository(dir.Path, new FakeLogger());
        repo.Save("a", KitWith(0, TestSamples.Constant(10, 0.5f)));
        Assert.True(File.Exists(Path.Combine(dir.Path, "a", "pad01.wav")));
        repo.Load("a");

        repo.Save("a", SamplerKit.Empty);
        Assert.False(File.Exists(Path.Combine(dir.Path, "a", "pad01.wav")));
        Assert.Null(repo.Load("a")!.Pads[0].Buffer);
    }

    [Fact]
    public void パッドが16個より少ないキットも保存できる()
    {
        using var dir = new TempDirectory();
        var repo = new KitRepository(dir.Path, new FakeLogger());
        Assert.Equal(KitSaveResult.Saved, repo.Save("a", new SamplerKit(Array.Empty<KitPad>(), SamplerPlayStyle.Pads, 0)));
        Assert.Equal(SamplerPlayStyle.Pads, repo.Load("a")!.Style);
    }

    [Fact]
    public void 名前が正しくなければ保存しない_nullキットは例外()
    {
        using var dir = new TempDirectory();
        var repo = new KitRepository(dir.Path, new FakeLogger());
        Assert.Equal(KitSaveResult.InvalidName, repo.Save("a/b", SamplerKit.Empty));
        Assert.Throws<ArgumentNullException>(() => repo.Save("a", null!));
    }

    [Fact]
    public void 書き込めなければ失敗を返してログに残す()
    {
        using var dir = new TempDirectory();
        Directory.CreateDirectory(dir.Path);
        string file = Path.Combine(dir.Path, "file");
        File.WriteAllText(file, "x");
        var logger = new FakeLogger();
        var repo = new KitRepository(file, logger);   // 保存先がファイルなのでフォルダを作れない
        Assert.Equal(KitSaveResult.Failed, repo.Save("a", SamplerKit.Empty));
        Assert.Contains(logger.Messages, m => m.StartsWith("E:", StringComparison.Ordinal));
        Assert.Empty(repo.ListKits());
    }

    [Fact]
    public void 壊れた設定ファイルとnullの設定ファイルは読めない()
    {
        using var dir = new TempDirectory();
        var logger = new FakeLogger();
        var repo = new KitRepository(dir.Path, logger);
        Directory.CreateDirectory(Path.Combine(dir.Path, "壊れ"));
        File.WriteAllText(Path.Combine(dir.Path, "壊れ", KitRepository.KitFileName), "{ これは JSON ではない");
        Directory.CreateDirectory(Path.Combine(dir.Path, "空"));
        File.WriteAllText(Path.Combine(dir.Path, "空", KitRepository.KitFileName), "null");
        Directory.CreateDirectory(Path.Combine(dir.Path, "設定なし"));

        Assert.Equal(new[] { "壊れ", "空" }, repo.ListKits());
        Assert.Null(repo.Load("壊れ"));
        Assert.Null(repo.Load("空"));
        Assert.Contains(logger.Messages, m => m.StartsWith("E:", StringComparison.Ordinal));
    }

    [Fact]
    public void 設定の不正な値は無視するか丸める_音がなければ空のパッド()
    {
        using var dir = new TempDirectory();
        var logger = new FakeLogger();
        var repo = new KitRepository(dir.Path, logger);
        string kitDir = Path.Combine(dir.Path, "k");
        Directory.CreateDirectory(kitDir);
        File.WriteAllText(Path.Combine(kitDir, KitRepository.KitFileName), """
            {
              "Style": "不明",
              "KeyboardPad": 99,
              "Pads": [
                { "Index": -1, "SampleFile": "pad01.wav" },
                { "Index": 16, "SampleFile": "pad01.wav" },
                { "Index": 0, "SampleFile": "" },
                { "Index": 1 },
                { "Index": 2, "SampleFile": "ない.wav" },
                { "Index": 3, "SampleFile": "../../外.wav" },
                { "Index": 4, "SampleFile": "pad05.wav", "Name": null }
              ]
            }
            """);
        MusicSoftware.Sampler.IO.SampleIo.WriteWav(TestSamples.Constant(10, 0.5f), Path.Combine(kitDir, "pad05.wav"));
        SamplerKit kit = repo.Load("k")!;
        Assert.Equal(SamplerPlayStyle.Pads, kit.Style);
        Assert.Equal(15, kit.KeyboardPad);
        Assert.All(kit.Pads.Take(4), p => Assert.Null(p.Buffer));
        Assert.Equal(string.Empty, kit.Pads[4].Settings.Name);
        Assert.Equal(10, kit.Pads[4].Buffer!.FrameCount);
        Assert.Contains(logger.Messages, m => m.StartsWith("W:", StringComparison.Ordinal));
    }

    [Fact]
    public void Padsがnullでも読める()
    {
        using var dir = new TempDirectory();
        var repo = new KitRepository(dir.Path, new FakeLogger());
        Directory.CreateDirectory(Path.Combine(dir.Path, "k"));
        File.WriteAllText(Path.Combine(dir.Path, "k", KitRepository.KitFileName), """{ "Pads": null }""");
        Assert.NotNull(repo.Load("k"));
    }

    [Fact]
    public void 削除するとキャッシュも消える()
    {
        using var dir = new TempDirectory();
        var repo = new KitRepository(dir.Path, new FakeLogger());
        repo.Save("a", SamplerKit.Empty);
        repo.Load("a");
        Assert.True(repo.Delete("a"));
        Assert.False(repo.Exists("a"));
        Assert.Null(repo.Load("a"));
    }

    [Fact]
    public void 削除_使用中のファイルがあると消せない_Windowsのみ()
    {
        using var dir = new TempDirectory();
        var logger = new FakeLogger();
        var repo = new KitRepository(dir.Path, logger);
        repo.Save("a", SamplerKit.Empty);
        bool deleted;
        using (new FileStream(Path.Combine(dir.Path, "a", KitRepository.KitFileName), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            deleted = repo.Delete("a");
        }

        // Windows では開いているファイルを消せない。Linux では消せる
        Assert.Equal(!OperatingSystem.IsWindows(), deleted);
    }

    [Fact]
    public void 作成_引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new KitRepository(null!, new FakeLogger()));
        Assert.Throws<ArgumentNullException>(() => new KitRepository("x", null!));
    }

    [Fact]
    public void パッドの設定_範囲外と数値でない値を直す()
    {
        PadSettings s = new PadSettings(null!, null!, 200, float.NaN, false, double.NaN, 99999).Normalize();
        Assert.Equal(string.Empty, s.Name);
        Assert.Equal(SampleRegion.Full, s.Region);
        Assert.Equal(127, s.RootNote);
        Assert.Equal(PadSettings.Default.Volume, s.Volume);
        Assert.Equal(0, s.AttackMs);
        Assert.Equal(PadSound.MaxEnvelopeMs, s.ReleaseMs);
        Assert.Equal(0f, (PadSettings.Default with { Volume = -1 }).Normalize().Volume);
    }

    [Fact]
    public void 空のパッドは音源にしない_音があれば設定を直して渡す()
    {
        Assert.Null(KitPad.Empty.ToSound());
        var pad = new KitPad(TestSamples.Constant(4, 1f), PadSettings.Default with { RootNote = -5 });
        PadSound sound = pad.ToSound()!;
        Assert.Equal(0, sound.RootNote);
        Assert.Equal(SamplerEngine.PadCount, SamplerKit.Empty.ToSounds().Pads.Count);
    }

    // ===== Issue #188：パン・音程・微調整・同時に鳴らさない組・逆再生（仕様書 3.8） =====

    [Fact]
    public void 追加した設定も保存して読み込むと戻る_音源へ渡す()
    {
        using var dir = new TempDirectory();
        var repo = new KitRepository(dir.Path, new FakeLogger());
        PadSettings settings = PadSettings.Default with { Name = "ハット", Pan = -0.3f, Tune = -5, FineTune = 25, ChokeGroup = 2, Reverse = true };
        Assert.Equal(KitSaveResult.Saved, repo.Save("ハット", KitWith(1, TestSamples.Constant(10, 0.5f), settings)));

        SamplerKit kit = new KitRepository(dir.Path, new FakeLogger()).Load("ハット")!;
        Assert.Equal(settings, kit.Pads[1].Settings);

        PadSound sound = kit.Pads[1].ToSound()!;
        Assert.Equal(-0.3f, sound.Pan, 4);
        Assert.Equal(-4.75, sound.Detune, 6);
        Assert.Equal(2, sound.ChokeGroup);
        Assert.True(sound.Reverse);
    }

    [Fact]
    public void 追加した設定がない古いキットは_中央_ずれなし_組なし_順再生で開く()
    {
        using var dir = new TempDirectory();
        var repo = new KitRepository(dir.Path, new FakeLogger());
        repo.Save("古い", KitWith(0, TestSamples.Constant(10, 0.5f)));

        // 追加前の版の kit.json（新しい項目がない）に書き換える
        string json = Path.Combine(dir.Path, "古い", KitRepository.KitFileName);
        string text = System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(json), ",\\s*\"(Pan|Tune|FineTune|ChokeGroup|Reverse)\":\\s*[^,}\\]]+", string.Empty);
        Assert.DoesNotContain("ChokeGroup", text, StringComparison.Ordinal);
        File.WriteAllText(json, text);

        PadSettings s = new KitRepository(dir.Path, new FakeLogger()).Load("古い")!.Pads[0].Settings;
        Assert.Equal(0f, s.Pan);
        Assert.Equal(0, s.Tune);
        Assert.Equal(0, s.FineTune);
        Assert.Equal(0, s.ChokeGroup);
        Assert.False(s.Reverse);
    }

    [Theory]
    [InlineData(float.NaN, 0f, 99, 24, 500, 100, 20, 8)]
    [InlineData(-3f, -1f, -99, -24, -500, -100, -1, 0)]
    [InlineData(0.5f, 0.5f, 3, 3, -7, -7, 4, 4)]
    public void 追加した設定の範囲外と数値でない値を直す(float pan, float panExpected, int tune, int tuneExpected, int fine, int fineExpected, int choke, int chokeExpected)
    {
        PadSettings s = (PadSettings.Default with { Pan = pan, Tune = tune, FineTune = fine, ChokeGroup = choke }).Normalize();
        Assert.Equal(panExpected, s.Pan);
        Assert.Equal(tuneExpected, s.Tune);
        Assert.Equal(fineExpected, s.FineTune);
        Assert.Equal(chokeExpected, s.ChokeGroup);
    }
}
