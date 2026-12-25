using System.IO.Compression;
using System.Text.Json.Nodes;
using MusicSoftware.Core.DataStorage;

namespace MusicSoftware.Core.Tests.DataStorage;

public class SettingsPackageTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 9, 30, 5);

    /// <summary>決まった中身の zip を作る。</summary>
    private static string MakeZip(TempFolder temp, params (string Name, string Text)[] entries)
    {
        string path = temp.Sub("p_" + Guid.NewGuid().ToString("N") + ".zip");
        using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach ((string name, string text) in entries)
            {
                ZipArchiveEntry entry = zip.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open());
                writer.Write(text);
            }
        }

        return path;
    }

    private const string Manifest = """{"format":1,"appVersion":"0.15.0","created":"2026-12-15T09:30:05"}""";

    [Fact]
    public void 書き出して確かめる_設定は持ち出し用に除き_音色とキットを入れる()
    {
        using var temp = new TempFolder();
        string settings = temp.Sub("roaming");
        temp.File(Path.Combine("roaming", "presets", "synth", "a.json"));
        temp.File(Path.Combine("roaming", "presets", "effects", "b.json"));
        temp.File(Path.Combine("roaming", "samples", "kit1", "kit.json"));
        temp.File(Path.Combine("roaming", "browser", "library.json")); // 入れない
        temp.File(Path.Combine("roaming", "settings.json"));            // files には入れない
        string zipPath = temp.Sub("out.zip");
        File.WriteAllText(zipPath, "古い"); // 上書きする
        var root = (JsonObject)JsonNode.Parse("""{"app":{"window":{},"bufferMs":80}}""")!;

        int count = SettingsPackage.Export(settings, root, zipPath, "0.15.0", Now);
        SettingsPackageInfo info = SettingsPackage.Inspect(zipPath);

        Assert.Equal(3, count);
        Assert.Equal(new SettingsPackageInfo("0.15.0", Now, true, 3), info);
        Assert.False(File.Exists(zipPath + ".tmp"));
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        Assert.Contains(zip.Entries, e => e.FullName == "files/samples/kit1/kit.json");
        Assert.DoesNotContain(zip.Entries, e => e.FullName.Contains("browser", StringComparison.Ordinal));
        using var reader = new StreamReader(zip.GetEntry("settings.json")!.Open());
        Assert.DoesNotContain("window", reader.ReadToEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public void 書き出し_設定なし_フォルダなし_ファイル0()
    {
        using var temp = new TempFolder();
        string zipPath = temp.Sub("out.zip");

        int count = SettingsPackage.Export(temp.Sub("ない"), null, zipPath, "0.15.0", Now);

        Assert.Equal(0, count);
        Assert.Equal(new SettingsPackageInfo("0.15.0", Now, false, 0), SettingsPackage.Inspect(zipPath));
    }

    [Fact]
    public void 書き出し_保存先に書けない_例外で一時ファイルを残さない()
    {
        using var temp = new TempFolder();
        string zipPath = Path.Combine(temp.Sub("ないフォルダ"), "out.zip");

        Assert.ThrowsAny<IOException>(() => SettingsPackage.Export(temp.Path, null, zipPath, "0.15.0", Now));
        Assert.False(File.Exists(zipPath + ".tmp"));
    }

    [Fact]
    public void 書き出し_置き換えに失敗_一時ファイルを消して例外()
    {
        using var temp = new TempFolder();
        string zipPath = temp.Sub("folder.zip");
        Directory.CreateDirectory(zipPath); // 同じ名前のフォルダがあると置き換えられない

        Assert.ThrowsAny<Exception>(() => SettingsPackage.Export(temp.Sub("ない"), null, zipPath, "0.15.0", Now));
        Assert.False(File.Exists(zipPath + ".tmp"));
    }

    [Fact]
    public void 引数なし_例外()
    {
        Assert.Throws<ArgumentException>(() => SettingsPackage.Export(" ", null, "a.zip", "v", Now));
        Assert.Throws<ArgumentException>(() => SettingsPackage.Export("/a", null, " ", "v", Now));
        Assert.Throws<ArgumentException>(() => SettingsPackage.Inspect(""));
        Assert.Throws<ArgumentException>(() => SettingsPackage.ExtractTo("", "/a"));
        Assert.Throws<ArgumentException>(() => SettingsPackage.ExtractTo("a.zip", ""));
    }

    [Fact]
    public void 版と日時が読めない_不明とnull()
    {
        using var temp = new TempFolder();
        string a = MakeZip(temp, ("manifest.json", """{"format":1,"appVersion":" ","created":"きのう"}"""));
        string b = MakeZip(temp, ("manifest.json", """{"format":1}"""));
        string c = MakeZip(temp, ("manifest.json", """{"format":1,"appVersion":3,"created":5}"""));

        Assert.Equal(new SettingsPackageInfo("不明", null, false, 0), SettingsPackage.Inspect(a));
        Assert.Equal(new SettingsPackageInfo("不明", null, false, 0), SettingsPackage.Inspect(b));
        Assert.Equal(new SettingsPackageInfo("不明", null, false, 0), SettingsPackage.Inspect(c));
    }

    [Theory]
    [InlineData("zipではない", "ファイルを読めませんでした")]
    [InlineData("説明なし", "manifest.json がありません")]
    [InlineData("説明が配列", "説明（manifest.json）が読めません")]
    [InlineData("説明が壊れている", "ファイルを読めませんでした")]
    [InlineData("形式の版なし", "説明（manifest.json）が読めません")]
    [InlineData("形式の版が文字", "説明（manifest.json）が読めません")]
    [InlineData("新しい形式", "アプリを更新してから")]
    [InlineData("読み込めない名前", "読み込めないファイル（../evil.txt）")]
    public void 読み込めないまとめ_理由つきの例外(string kind, string expected)
    {
        using var temp = new TempFolder();
        string path = kind switch
        {
            "zipではない" => temp.File("bad.zip"),
            "説明なし" => MakeZip(temp, ("settings.json", "{}")),
            "説明が配列" => MakeZip(temp, ("manifest.json", "[]")),
            "説明が壊れている" => MakeZip(temp, ("manifest.json", "{")),
            "形式の版なし" => MakeZip(temp, ("manifest.json", """{"appVersion":"1"}""")),
            "形式の版が文字" => MakeZip(temp, ("manifest.json", """{"format":"1"}""")),
            "新しい形式" => MakeZip(temp, ("manifest.json", """{"format":2}""")),
            _ => MakeZip(temp, ("manifest.json", Manifest), ("../evil.txt", "x")),
        };

        SettingsPackageException ex = Assert.Throws<SettingsPackageException>(() => SettingsPackage.Inspect(path));

        Assert.Contains(expected, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void 数と大きさの上限を超える_例外()
    {
        using var temp = new TempFolder();
        string path = MakeZip(temp, ("manifest.json", Manifest), ("files/presets/a.json", "12345"), ("files/presets/b.json", "12345"));

        Assert.Contains("多すぎる", Assert.Throws<SettingsPackageException>(() => SettingsPackage.Inspect(path, 2, long.MaxValue)).Message, StringComparison.Ordinal);
        Assert.Contains("大きすぎる", Assert.Throws<SettingsPackageException>(() => SettingsPackage.Inspect(path, 10, 70)).Message, StringComparison.Ordinal);
        Assert.Equal(2, SettingsPackage.Inspect(path, 3, 1000).FileCount);
    }

    [Theory]
    [InlineData("manifest.json", true)]
    [InlineData("settings.json", true)]
    [InlineData("files/presets/synth/a.json", true)]
    [InlineData("files/drums/k.wav", true)]
    [InlineData("files/samples/kit/kit.json", true)]
    [InlineData("files/browser/library.json", false)]
    [InlineData("files/presets", false)]
    [InlineData("files/presets/../../x", false)]
    [InlineData("files/presets/./x", false)]
    [InlineData("files/presets//x", false)]
    [InlineData("other/presets/x", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData(@"files\presets\x", false)]
    [InlineData("C:/x", false)]
    [InlineData("readme.txt", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void 入れてよい名前(string? name, bool expected)
    {
        Assert.Equal(expected, SettingsPackage.IsAllowedEntryName(name));
    }

    [Fact]
    public void 取り出す_前の中身を消し_フォルダの項目は飛ばす()
    {
        using var temp = new TempFolder();
        string path = MakeZip(temp, ("manifest.json", Manifest), ("files/presets/", ""), ("files/presets/a.json", "A"), ("settings.json", "{}"));
        string dest = temp.Sub("dest");
        temp.File(Path.Combine("dest", "old.txt"));

        SettingsPackageInfo info = SettingsPackage.ExtractTo(path, dest);

        Assert.Equal(1, info.FileCount);
        Assert.False(File.Exists(Path.Combine(dest, "old.txt")));
        Assert.Equal("A", File.ReadAllText(Path.Combine(dest, "files", "presets", "a.json")));
        Assert.True(File.Exists(Path.Combine(dest, "settings.json")));
    }

    [Fact]
    public void 取り出す_読めない_理由つきの例外()
    {
        using var temp = new TempFolder();
        string notZip = temp.File("bad.zip");
        string blocker = temp.File("blocker"); // 取り出す先の親がファイルで作れない
        string ok = MakeZip(temp, ("manifest.json", Manifest));

        Assert.Throws<SettingsPackageException>(() => SettingsPackage.ExtractTo(notZip, temp.Sub("d")));
        Assert.Throws<SettingsPackageException>(() => SettingsPackage.ExtractTo(ok, Path.Combine(blocker, "d")));
    }

    [Fact]
    public void 既定のファイル名()
    {
        Assert.Equal("MusicSoftwareP1_設定_20261215.zip", SettingsPackage.DefaultFileName(Now));
    }
}
