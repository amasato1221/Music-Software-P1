using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests;

public class JsonSettingsStoreTests
{
    private sealed class Sample
    {
        public int Number { get; set; } = 1;
        public string Text { get; set; } = "既定";
    }

    private static string NewPath() => Path.Combine(Path.GetTempPath(), "msset_" + Guid.NewGuid(), "settings.json");

    [Fact]
    public void ファイルなし_既定値を返す()
    {
        var store = new JsonSettingsStore(NewPath());
        Sample s = store.Load<Sample>("x");
        Assert.Equal(1, s.Number);
    }

    [Fact]
    public void 保存して読み直す_同じ値_区画ごとに独立()
    {
        string path = NewPath();
        var store = new JsonSettingsStore(path);
        store.Save("a", new Sample { Number = 5, Text = "日本語" });
        store.Save("b", new AppSettings { BufferMs = 80, AutoUpdate = false });
        store.Flush();

        var reloaded = new JsonSettingsStore(path);
        Assert.Equal(5, reloaded.Load<Sample>("a").Number);
        Assert.Equal("日本語", reloaded.Load<Sample>("a").Text);
        Assert.Equal(80, reloaded.Load<AppSettings>("b").BufferMs);
        Assert.False(reloaded.Load<AppSettings>("b").AutoUpdate);
        Assert.Contains("日本語", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void 区画の内容が型に合わない_既定値_警告ログ()
    {
        string path = NewPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\"a\": {\"number\": \"文字\"}, \"b\": {\"number\": 7}}");
        var logger = new RecordingLogger();
        var store = new JsonSettingsStore(path, logger);
        Assert.Equal(1, store.Load<Sample>("a").Number);
        Assert.Equal(7, store.Load<Sample>("b").Number);
        Assert.Contains(logger.Messages, m => m.StartsWith("WARN"));
    }

    [Fact]
    public void 区画がnull_既定値()
    {
        string path = NewPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\"a\": null}");
        Assert.Equal(1, new JsonSettingsStore(path).Load<Sample>("a").Number);
    }

    [Fact]
    public void ファイル全体が壊れている_退避して既定値()
    {
        string path = NewPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ 壊れた");
        var logger = new RecordingLogger();
        var store = new JsonSettingsStore(path, logger);
        Assert.Equal(1, store.Load<Sample>("a").Number);
        Assert.True(File.Exists(path + ".broken"));
        Assert.Contains(logger.Messages, m => m.StartsWith("WARN"));
    }

    [Fact]
    public void ファイルの中身が配列_既定値()
    {
        string path = NewPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "[1,2]");
        Assert.Equal(1, new JsonSettingsStore(path).Load<Sample>("a").Number);
    }

    [Fact]
    public void ファイルの中身がnull_既定値()
    {
        string path = NewPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "null");
        Assert.Equal(1, new JsonSettingsStore(path).Load<Sample>("a").Number);
    }

    [Fact]
    public void 壊れたファイルを退避できない_続行する()
    {
        string path = NewPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ 壊れた");
        Directory.CreateDirectory(path + ".broken"); // 同名フォルダがあるとコピーできない
        var store = new JsonSettingsStore(path);
        Assert.Equal(1, store.Load<Sample>("a").Number);
    }

    [Fact]
    public void 書き出し失敗_エラーログで続行()
    {
        string path = NewPath();
        Directory.CreateDirectory(path); // 設定ファイルと同名のフォルダがあると書けない
        var logger = new RecordingLogger();
        var store = new JsonSettingsStore(path, logger);
        store.Save("a", new Sample());
        store.Flush();
        Assert.Contains(logger.Messages, m => m.StartsWith("ERROR"));
    }

    [Fact]
    public void フォルダなしのファイル名_カレントに書ける()
    {
        string name = "msset_" + Guid.NewGuid() + ".json";
        var store = new JsonSettingsStore(name);
        store.Save("a", new Sample());
        store.Flush();
        Assert.True(File.Exists(name));
        File.Delete(name);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void 引数不正_例外(string bad)
    {
        Assert.Throws<ArgumentException>(() => new JsonSettingsStore(bad));
        var store = new JsonSettingsStore(NewPath());
        Assert.Throws<ArgumentException>(() => store.Load<Sample>(bad));
        Assert.Throws<ArgumentException>(() => store.Save(bad, new Sample()));
        Assert.Throws<ArgumentNullException>(() => store.Save<Sample>("a", null!));
    }
}

public class AppSettingsTests
{
    [Fact]
    public void 既定値()
    {
        var s = new AppSettings();
        Assert.Null(s.LastModeId);
        Assert.Null(s.Window);
        Assert.Null(s.OutputDeviceId);
        Assert.Equal(50, s.BufferMs);
        Assert.Null(s.MidiInputDevice);
        Assert.True(s.AutoUpdate);
        Assert.Contains(50, AppSettings.BufferChoices);
        Assert.Equal(AudioOutputMode.Shared, s.OutputMode);
    }

    [Fact]
    public void 出力の方式_保存して読み込める_古い設定は標準()
    {
        string path = Path.Combine(Path.GetTempPath(), "msset_" + Guid.NewGuid(), "settings.json");
        var store = new JsonSettingsStore(path);
        store.Save("a", new AppSettings { OutputMode = AudioOutputMode.Exclusive });
        store.Flush();
        Assert.Contains("\"Exclusive\"", File.ReadAllText(path));   // 名前で保存する
        Assert.Equal(AudioOutputMode.Exclusive, new JsonSettingsStore(path).Load<AppSettings>("a").OutputMode);

        // 方式を持たない古い設定ファイル
        File.WriteAllText(path, "{\"b\":{\"bufferMs\":80}}");
        AppSettings old = new JsonSettingsStore(path).Load<AppSettings>("b");
        Assert.Equal(80, old.BufferMs);
        Assert.Equal(AudioOutputMode.Shared, old.OutputMode);
    }
}

public class WindowPlacementValidatorTests
{
    private static WindowPlacement P(double l, double t, double w, double h, bool max = false) =>
        new() { Left = l, Top = t, Width = w, Height = h, Maximized = max };

    [Fact]
    public void 画面内_そのまま()
    {
        WindowPlacement r = WindowPlacementValidator.Validate(P(100, 100, 1000, 700, true), 0, 0, 1920, 1080)!;
        Assert.Equal((100.0, 100.0, 1000.0, 700.0, true), (r.Left, r.Top, r.Width, r.Height, r.Maximized));
    }

    [Fact]
    public void 画面外_画面内へ戻す()
    {
        WindowPlacement r = WindowPlacementValidator.Validate(P(5000, -300, 1000, 700), 0, 0, 1920, 1080)!;
        Assert.Equal(920, r.Left);
        Assert.Equal(0, r.Top);
    }

    [Fact]
    public void 小さすぎ大きすぎ_範囲に丸める()
    {
        WindowPlacement small = WindowPlacementValidator.Validate(P(0, 0, 100, 100), 0, 0, 1920, 1080)!;
        Assert.Equal((800.0, 600.0), (small.Width, small.Height));
        WindowPlacement big = WindowPlacementValidator.Validate(P(0, 0, 5000, 5000), 0, 0, 1920, 1080)!;
        Assert.Equal((1920.0, 1080.0), (big.Width, big.Height));
    }

    [Fact]
    public void 画面が最小サイズより小さい_画面サイズにする()
    {
        WindowPlacement r = WindowPlacementValidator.Validate(P(0, 0, 100, 100), 0, 0, 640, 480)!;
        Assert.Equal((640.0, 480.0), (r.Width, r.Height));
    }

    /// <summary>
    /// 判定「saved is null || Width が NaN || Height が NaN || 画面幅 &lt;= 0 || 画面高さ &lt;= 0」の条件網羅。
    /// 各条件を1つずつ真にしたもの（他は偽）と、すべて偽のもの。|| のため1つ真なら後ろは評価されない。
    /// </summary>
    [Theory]
    [InlineData(true, false, false, 1920, 1080, false)]   // 条件1のみ真
    [InlineData(false, true, false, 1920, 1080, false)]   // 条件2のみ真
    [InlineData(false, false, true, 1920, 1080, false)]   // 条件3のみ真
    [InlineData(false, false, false, 0, 1080, false)]     // 条件4のみ真
    [InlineData(false, false, false, 1920, 0, false)]     // 条件5のみ真
    [InlineData(false, false, false, 1920, 1080, true)]   // すべて偽
    public void 無効な入力の判定(bool isNull, bool widthNaN, bool heightNaN, double sw, double sh, bool expectResult)
    {
        WindowPlacement? saved = isNull ? null : P(0, 0, widthNaN ? double.NaN : 1000, heightNaN ? double.NaN : 700);
        Assert.Equal(expectResult, WindowPlacementValidator.Validate(saved, 0, 0, sw, sh) is not null);
    }
}
