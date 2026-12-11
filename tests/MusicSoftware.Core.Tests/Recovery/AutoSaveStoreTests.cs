using System.Diagnostics;
using MusicSoftware.Core.Recovery;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests.Recovery;

/// <summary>
/// 復元用コピーの置き場所（AutoSaveStore）とプロセスの印（ProcessIdentity）のテスト（Issue #104）。
/// 複合条件の組み合わせは docs/tests/自動保存_テスト仕様書.md の MCC 表を参照。
/// </summary>
public sealed class AutoSaveStoreTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc);
    private static readonly ProcessIdentity Owner12 = new(12, Start);
    private static readonly ProcessIdentity Owner123 = new(123, Start);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "msautosave_" + Guid.NewGuid(), "autosave");
    private readonly RecordingLogger _logger = new();

    public void Dispose()
    {
        string parent = Path.GetDirectoryName(_folder)!;
        if (Directory.Exists(parent))
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    private AutoSaveStore Store() => new(_folder, _logger);

    private static AutoSaveSnapshot Snap(string content = "{\"a\":1}", string? original = null) => new(content, ".msproj", original);

    private static bool NobodyAlive(ProcessIdentity _) => false;

    // ───── 作成 ─────

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void 作成_フォルダが空_例外(string? folder)
    {
        Assert.Throws<ArgumentException>(() => new AutoSaveStore(folder!));
    }

    [Fact]
    public void 作成_フォルダとログなし()
    {
        var store = new AutoSaveStore(_folder);
        Assert.Equal(_folder, store.Folder);
        Assert.Empty(store.FindRecoverable(NobodyAlive));
    }

    // ───── 書く ─────

    [Fact]
    public void 書く_フォルダを作り中身と説明を置く_書きかけは残らない()
    {
        Store().Write(Owner12, "sequencer", "シーケンサー", Snap(original: "C:/曲/a.msproj"), Start.AddMinutes(3));

        Assert.Equal("{\"a\":1}", File.ReadAllText(Path.Combine(_folder, "sequencer-12.msproj")));
        Assert.True(File.Exists(Path.Combine(_folder, "sequencer-12" + AutoSaveStore.MetaSuffix)));
        Assert.Empty(Directory.GetFiles(_folder, "*" + AutoSaveStore.TempSuffix));

        RecoveryItem item = Assert.Single(Store().FindRecoverable(NobodyAlive));
        Assert.Equal("sequencer", item.SourceId);
        Assert.Equal("シーケンサー", item.SourceName);
        Assert.Equal("C:/曲/a.msproj", item.OriginalPath);
        Assert.Equal(Start.AddMinutes(3), item.SavedUtc);
        Assert.Equal(Owner12, item.Owner);
        Assert.Equal("a.msproj", item.DocumentName);
    }

    [Fact]
    public void 書く_2回目は置き換える()
    {
        AutoSaveStore store = Store();
        store.Write(Owner12, "sequencer", "シーケンサー", Snap("1"), Start);
        store.Write(Owner12, "sequencer", "シーケンサー", Snap("2"), Start.AddMinutes(1));

        RecoveryItem item = Assert.Single(store.FindRecoverable(NobodyAlive));
        Assert.Equal("2", store.ReadContent(item));
        Assert.Equal(Start.AddMinutes(1), item.SavedUtc);
        Assert.Null(item.OriginalPath);
        Assert.Equal("無題", item.DocumentName);
    }

    [Fact]
    public void 書く_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => Store().Write(null!, "s", "s", Snap(), Start));
        Assert.Throws<ArgumentNullException>(() => Store().Write(Owner12, "s", "s", null!, Start));
    }

    [Fact]
    public void ファイル名_使えない文字は置き換える()
    {
        Assert.Equal("a_b-12", AutoSaveStore.BaseName(Owner12, "a/b"));
        Assert.Equal("sequencer-123", AutoSaveStore.BaseName(Owner123, "sequencer"));
    }

    // ───── 消す ─────

    [Fact]
    public void 消す_フォルダがない_何もしない()
    {
        Store().Delete(Owner12, "sequencer");
        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public void 消す_自分の分だけ_番号の頭が同じ別プロセスとほかのモードは残す()
    {
        AutoSaveStore store = Store();
        store.Write(Owner12, "sequencer", "シーケンサー", Snap(), Start);
        store.Write(Owner123, "sequencer", "シーケンサー", Snap(), Start);
        store.Write(Owner12, "sampler", "サンプラー", Snap(), Start);
        File.WriteAllText(Path.Combine(_folder, "sequencer-12.msproj" + AutoSaveStore.TempSuffix), "書きかけ");

        store.Delete(Owner12, "sequencer");

        Assert.Equal(
            new[] { "sampler-12.autosave.json", "sampler-12.msproj", "sequencer-123.autosave.json", "sequencer-123.msproj" },
            Directory.GetFiles(_folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void 消す_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => Store().Delete(null!, "s"));
    }

    // ───── 一覧 ─────

    [Fact]
    public void 一覧_フォルダがない_空()
    {
        Assert.Empty(Store().FindRecoverable(NobodyAlive));
        Assert.Empty(_logger.Messages);
    }

    [Fact]
    public void 一覧_関数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => Store().FindRecoverable(null!));
    }

    public static IEnumerable<object[]> HandledErrors() => new[]
    {
        new object[] { new IOException("IO") },
        new object[] { new UnauthorizedAccessException("権限") },
    };

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void 一覧_フォルダを読めない_空でログに残す(Exception error)
    {
        var store = new AutoSaveStore(_folder, _logger, new FailingFiles("EnumerateFiles", error));
        Assert.Empty(store.FindRecoverable(NobodyAlive));
        Assert.Equal("WARN 自動保存のフォルダを読めませんでした", Assert.Single(_logger.Messages));
    }

    [Fact]
    public void 一覧_フォルダの想定外の例外_そのまま投げる()
    {
        var store = new AutoSaveStore(_folder, _logger, new FailingFiles("EnumerateFiles", new InvalidOperationException()));
        Assert.Throws<InvalidOperationException>(() => store.FindRecoverable(NobodyAlive));
    }

    [Fact]
    public void 一覧_動いているアプリの分と中身がない分は除く_新しい順()
    {
        AutoSaveStore store = Store();
        store.Write(Owner12, "sequencer", "シーケンサー", Snap(), Start.AddMinutes(1));
        store.Write(Owner123, "sequencer", "シーケンサー", Snap(), Start.AddMinutes(5));
        store.Write(new ProcessIdentity(7, Start), "sequencer", "シーケンサー", Snap(), Start.AddMinutes(3));
        store.Write(new ProcessIdentity(8, Start), "sequencer", "シーケンサー", Snap(), Start.AddMinutes(9));
        File.Delete(Path.Combine(_folder, "sequencer-8.msproj"));

        IReadOnlyList<RecoveryItem> items = store.FindRecoverable(o => o.ProcessId == 7);

        Assert.Equal(new[] { 123, 12 }, items.Select(i => i.Owner.ProcessId));
    }

    [Theory]
    [InlineData("{ 壊れた", "WARN 自動保存の説明ファイルを読めませんでした: x.autosave.json")]
    [InlineData("null", "WARN 自動保存の説明ファイルに必要な項目がありません: x.autosave.json")]
    [InlineData("{\"DataFile\":\"x.msproj\"}", "WARN 自動保存の説明ファイルに必要な項目がありません: x.autosave.json")]
    [InlineData("{\"SourceId\":\"\",\"DataFile\":\"x.msproj\"}", "WARN 自動保存の説明ファイルに必要な項目がありません: x.autosave.json")]
    [InlineData("{\"SourceId\":\"s\"}", "WARN 自動保存の説明ファイルに必要な項目がありません: x.autosave.json")]
    [InlineData("{\"SourceId\":\"s\",\"DataFile\":\"\"}", "WARN 自動保存の説明ファイルに必要な項目がありません: x.autosave.json")]
    public void 一覧_説明ファイルが壊れている_除いてログに残す(string json, string log)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "x.msproj"), "{}");
        File.WriteAllText(Path.Combine(_folder, "x" + AutoSaveStore.MetaSuffix), json);

        Assert.Empty(Store().FindRecoverable(NobodyAlive));
        Assert.Equal(log, Assert.Single(_logger.Messages));
    }

    [Fact]
    public void 一覧_名前がない_IDで代用()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "x.msproj"), "{}");
        File.WriteAllText(Path.Combine(_folder, "x" + AutoSaveStore.MetaSuffix), "{\"SourceId\":\"sequencer\",\"DataFile\":\"x.msproj\"}");

        Assert.Equal("sequencer", Assert.Single(Store().FindRecoverable(NobodyAlive)).SourceName);
    }

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void 一覧_説明ファイルを読めない_除いてログに残す(Exception error)
    {
        Store().Write(Owner12, "sequencer", "シーケンサー", Snap(), Start);
        var store = new AutoSaveStore(_folder, _logger, new FailingFiles("ReadAllText", error));
        Assert.Empty(store.FindRecoverable(NobodyAlive));
        Assert.Single(_logger.Messages);
    }

    [Fact]
    public void 一覧_説明ファイルの想定外の例外_そのまま投げる()
    {
        Store().Write(Owner12, "sequencer", "シーケンサー", Snap(), Start);
        var store = new AutoSaveStore(_folder, _logger, new FailingFiles("ReadAllText", new InvalidOperationException()));
        Assert.Throws<InvalidOperationException>(() => store.FindRecoverable(NobodyAlive));
    }

    // ───── 読む・捨てる ─────

    [Fact]
    public void 捨てる_中身と説明を消す_もうない場合も例外にしない()
    {
        AutoSaveStore store = Store();
        store.Write(Owner12, "sequencer", "シーケンサー", Snap(), Start);
        RecoveryItem item = Assert.Single(store.FindRecoverable(NobodyAlive));

        store.Discard(item);
        Assert.Empty(Directory.GetFiles(_folder));
        store.Discard(item);
    }

    [Fact]
    public void 読む捨てる_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => Store().ReadContent(null!));
        Assert.Throws<ArgumentNullException>(() => Store().Discard(null!));
    }

    // ───── プロセスの印 ─────

    [Fact]
    public void 印_今のプロセスは動いている()
    {
        using Process me = Process.GetCurrentProcess();
        Assert.Equal(me.Id, ProcessIdentity.Current.ProcessId);
        Assert.True(ProcessIdentity.IsAlive(ProcessIdentity.Current));
    }

    [Fact]
    public void 印_同じ番号でも開始時刻が違えば別のプロセス()
    {
        var reused = ProcessIdentity.Current with { StartedUtc = ProcessIdentity.Current.StartedUtc.AddHours(-1) };
        Assert.False(ProcessIdentity.IsAlive(reused));
    }

    [Fact]
    public void 印_その番号のプロセスがない_動いていない()
    {
        Assert.False(ProcessIdentity.IsAlive(new ProcessIdentity(int.MaxValue, Start)));
        Assert.Throws<ArgumentNullException>(() => ProcessIdentity.IsAlive(null!));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(2000, true)]
    [InlineData(-2000, true)]
    [InlineData(2001, false)]
    [InlineData(-2001, false)]
    public void 印_開始時刻は2秒までの差を同じとみなす(int diffMs, bool expected)
    {
        Assert.Equal(expected, ProcessIdentity.IsSameStart(Start.AddMilliseconds(diffMs), Start));
    }
}
