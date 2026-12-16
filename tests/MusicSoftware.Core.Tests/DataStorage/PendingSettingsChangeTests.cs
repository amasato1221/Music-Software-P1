using System.IO.Compression;
using System.Text.Json.Nodes;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests.DataStorage;

public class PendingSettingsChangeTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 9, 30, 5);

    private static string SettingsOf(TempFolder temp) => Path.Combine(temp.Path, "settings.json");

    private static JsonObject ReadSettings(TempFolder temp) => (JsonObject)JsonNode.Parse(File.ReadAllText(SettingsOf(temp)))!;

    /// <summary>ほかの PC で書き出したまとめを作る。</summary>
    private static string MakePackage(TempFolder temp, string? settingsJson)
    {
        using var source = new TempFolder();
        source.File(Path.Combine("presets", "synth", "新しい音色.json"), 3);
        string zip = temp.Sub("package_" + Guid.NewGuid().ToString("N") + ".zip");
        JsonObject? root = settingsJson is null ? null : (JsonObject)JsonNode.Parse(settingsJson)!;
        SettingsPackage.Export(source.Path, root, zip, "0.15.0", Now);
        return zip;
    }

    [Fact]
    public void 予約なし_何もしない()
    {
        using var temp = new TempFolder();
        var pending = new PendingSettingsChange(temp.Path);

        Assert.Equal(PendingSettingsKind.None, pending.Pending);
        Assert.Same(PendingSettingsResult.Nothing, pending.ApplyAtStartup(Now));
        pending.Cancel(); // 予約がなくても例外にならない
    }

    [Fact]
    public void 初期化_次の起動でバックアップしてから初期値_予約は消える()
    {
        using var temp = new TempFolder();
        File.WriteAllText(SettingsOf(temp), """{"app":{"bufferMs":80,"welcomeShown":true},"sequencer":{"bpm":140}}""");
        var logger = new RecordingLogger();
        var pending = new PendingSettingsChange(temp.Path, logger);

        pending.RequestReset();
        Assert.Equal(PendingSettingsKind.Reset, pending.Pending);
        PendingSettingsResult result = pending.ApplyAtStartup(Now);

        Assert.Equal(PendingSettingsKind.Reset, result.Kind);
        Assert.True(result.Succeeded);
        Assert.Equal("設定を初期値に戻しました。", result.Message);
        Assert.Equal(Path.Combine(temp.Path, "backup", "settings-20261215-093005.json"), result.BackupPath);
        Assert.Contains("bufferMs", File.ReadAllText(result.BackupPath!), StringComparison.Ordinal);
        Assert.Equal("""{"app":{"welcomeShown":true}}""", ReadSettings(temp).ToJsonString());
        Assert.Equal(PendingSettingsKind.None, pending.Pending);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "pending")));
        Assert.Contains(logger.Messages, m => m.Contains("初期値に戻しました", StringComparison.Ordinal));
    }

    [Fact]
    public void 初期化_設定のファイルがない_壊れている_空として戻す()
    {
        using var none = new TempFolder();
        var p1 = new PendingSettingsChange(none.Path);
        p1.RequestReset();
        PendingSettingsResult r1 = p1.ApplyAtStartup(Now);

        using var broken = new TempFolder();
        File.WriteAllText(SettingsOf(broken), "{壊れ");
        var p2 = new PendingSettingsChange(broken.Path);
        p2.RequestReset();
        PendingSettingsResult r2 = p2.ApplyAtStartup(Now);

        Assert.True(r1.Succeeded);
        Assert.Null(r1.BackupPath);
        Assert.Equal("{}", ReadSettings(none).ToJsonString());
        Assert.True(r2.Succeeded);
        Assert.NotNull(r2.BackupPath);
        Assert.Equal("{}", ReadSettings(broken).ToJsonString());
    }

    [Fact]
    public void 読み込み_次の起動で設定を合わせ_音色を上書きで足す()
    {
        using var temp = new TempFolder();
        File.WriteAllText(SettingsOf(temp), """{"app":{"outputDeviceId":"今の","bufferMs":50}}""");
        string oldPreset = temp.File(Path.Combine("presets", "synth", "前からある.json"), 1);
        string zip = MakePackage(temp, """{"app":{"outputDeviceId":"前の","bufferMs":120}}""");
        var pending = new PendingSettingsChange(temp.Path);

        SettingsPackageInfo info = pending.RequestImport(zip);
        Assert.Equal(PendingSettingsKind.Import, pending.Pending);
        PendingSettingsResult result = pending.ApplyAtStartup(Now);

        Assert.Equal(1, info.FileCount);
        Assert.Equal(new PendingSettingsResult(PendingSettingsKind.Import, true, result.BackupPath, "設定のまとめを読み込みました。"), result);
        Assert.NotNull(result.BackupPath);
        Assert.Equal(120, ReadSettings(temp)["app"]!["bufferMs"]!.GetValue<int>());
        Assert.Equal("今の", ReadSettings(temp)["app"]!["outputDeviceId"]!.GetValue<string>());
        Assert.True(File.Exists(Path.Combine(temp.Path, "presets", "synth", "新しい音色.json")));
        Assert.True(File.Exists(oldPreset));
        Assert.Equal(PendingSettingsKind.None, pending.Pending);
    }

    [Fact]
    public void 読み込み_設定の入っていないまとめ_今の設定のPCごとの項目だけになる()
    {
        using var temp = new TempFolder();
        File.WriteAllText(SettingsOf(temp), """{"app":{"outputDeviceId":"今の","bufferMs":50}}""");
        string zip = MakePackage(temp, null);
        var pending = new PendingSettingsChange(temp.Path);
        pending.RequestImport(zip);

        Assert.True(pending.ApplyAtStartup(Now).Succeeded);
        Assert.Equal("""{"app":{"outputDeviceId":"今の"}}""", ReadSettings(temp).ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }));
    }

    [Fact]
    public void 予約は最後の1つ_初期化の後に読み込み_読み込みの後に初期化()
    {
        using var temp = new TempFolder();
        string zip = MakePackage(temp, "{}");
        var pending = new PendingSettingsChange(temp.Path);

        pending.RequestReset();
        pending.RequestImport(zip);
        Assert.Equal(PendingSettingsKind.Import, pending.Pending);
        Assert.False(File.Exists(Path.Combine(temp.Path, "pending", "reset")));

        pending.RequestReset();
        Assert.Equal(PendingSettingsKind.Reset, pending.Pending);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "pending", "import")));

        pending.Cancel();
        Assert.Equal(PendingSettingsKind.None, pending.Pending);
    }

    [Fact]
    public void 読み込めないまとめ_今の予約を残して例外()
    {
        using var temp = new TempFolder();
        string bad = temp.File("bad.zip");
        var pending = new PendingSettingsChange(temp.Path);
        pending.RequestReset();

        Assert.Throws<SettingsPackageException>(() => pending.RequestImport(bad));
        Assert.Equal(PendingSettingsKind.Reset, pending.Pending);
    }

    [Fact]
    public void 取り出しに失敗_途中のものを残さず例外()
    {
        using var temp = new TempFolder();
        string zip = MakePackage(temp, "{}");
        File.WriteAllText(Path.Combine(temp.Path, "pending"), "ファイルなので中に作れない");
        var pending = new PendingSettingsChange(temp.Path);

        Assert.Throws<SettingsPackageException>(() => pending.RequestImport(zip));
        Assert.Equal(PendingSettingsKind.None, pending.Pending);
    }

    [Fact]
    public void 反映に失敗_失敗の文を返し予約は消す()
    {
        using var reset = new TempFolder();
        Directory.CreateDirectory(SettingsOf(reset)); // settings.json と同じ名前のフォルダがあると書けない
        var p1 = new PendingSettingsChange(reset.Path, new RecordingLogger());
        p1.RequestReset();

        using var import = new TempFolder();
        Directory.CreateDirectory(SettingsOf(import));
        var p2 = new PendingSettingsChange(import.Path);
        p2.RequestImport(MakePackage(import, "{}"));

        PendingSettingsResult r1 = p1.ApplyAtStartup(Now);
        PendingSettingsResult r2 = p2.ApplyAtStartup(Now);

        Assert.Equal(new PendingSettingsResult(PendingSettingsKind.Reset, false, null, "設定を初期値に戻せませんでした。"), r1);
        Assert.Equal(new PendingSettingsResult(PendingSettingsKind.Import, false, null, "設定のまとめを読み込めませんでした。"), r2);
        Assert.Equal(PendingSettingsKind.None, p1.Pending);
        Assert.Equal(PendingSettingsKind.None, p2.Pending);
    }

    [Fact]
    public void 予約を消せない_ログに残して結果は返す()
    {
        using var temp = new TempFolder();
        var logger = new RecordingLogger();
        bool fail = false;
        var pending = new PendingSettingsChange(temp.Path, logger, p =>
        {
            if (fail)
            {
                throw new UnauthorizedAccessException();
            }

            Directory.Delete(p, recursive: true);
        });
        pending.RequestReset();
        fail = true;

        PendingSettingsResult result = pending.ApplyAtStartup(Now);

        Assert.True(result.Succeeded);
        Assert.Contains(logger.Messages, m => m.Contains("予約を消せませんでした", StringComparison.Ordinal));
    }

    [Fact]
    public void 読み込み_音色の入っていないまとめ_設定だけ反映()
    {
        using var temp = new TempFolder();
        using var empty = new TempFolder();
        string zip = temp.Sub("empty.zip");
        SettingsPackage.Export(empty.Path, new JsonObject { ["sequencer"] = new JsonObject { ["bpm"] = 99 } }, zip, "0.15.0", Now);
        var pending = new PendingSettingsChange(temp.Path);
        pending.RequestImport(zip);

        Assert.True(pending.ApplyAtStartup(Now).Succeeded);
        Assert.Equal(99, ReadSettings(temp)["sequencer"]!["bpm"]!.GetValue<int>());
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "presets")));
    }

    [Fact]
    public void 設定のファイルを読む_ない_壊れている_読める_開けない()
    {
        using var temp = new TempFolder();
        Assert.Null(PendingSettingsChange.ReadSettingsFile(temp.Path));

        File.WriteAllText(SettingsOf(temp), "{壊れ");
        Assert.Null(PendingSettingsChange.ReadSettingsFile(temp.Path));

        File.WriteAllText(SettingsOf(temp), """{"a":1}""");
        Assert.Equal("""{"a":1}""", PendingSettingsChange.ReadSettingsFile(temp.Path)!.ToJsonString());

        var logger = new RecordingLogger();
        using (new FileStream(SettingsOf(temp), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(PendingSettingsChange.ReadSettingsFile(temp.Path, logger));
            Assert.Null(PendingSettingsChange.ReadSettingsFile(temp.Path)); // ログなしでも同じ
        }

        Assert.Contains(logger.Messages, m => m.Contains("設定を読めませんでした", StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => PendingSettingsChange.ReadSettingsFile(" "));
    }

    [Fact]
    public void 引数なし_例外()
    {
        Assert.Throws<ArgumentException>(() => new PendingSettingsChange(""));
    }
}
