using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// ファイル操作の失敗時の例外フィルター（「IOException または UnauthorizedAccessException なら続行」）の条件網羅。
/// 各条件を真にした場合と、どちらも偽（それ以外の例外）の場合を確かめる。
/// </summary>
public class FileFailureTests
{
    private sealed class Sample
    {
        public int Number { get; set; } = 1;
    }

    public static IEnumerable<object[]> HandledErrors() => new[]
    {
        new object[] { new IOException("IO") },
        new object[] { new UnauthorizedAccessException("権限") },
    };

    private static string ExistingSettingsFile(string content)
    {
        string path = Path.Combine(Path.GetTempPath(), "msfail_" + Guid.NewGuid(), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void 設定_読み込み失敗_既定値で続行(Exception error)
    {
        string path = ExistingSettingsFile("{\"a\":{\"number\":5}}");
        var store = new JsonSettingsStore(path, new RecordingLogger(), new FailingFiles("ReadAllText", error));
        Assert.Equal(1, store.Load<Sample>("a").Number);
    }

    [Fact]
    public void 設定_読み込みで想定外の例外_そのまま投げる()
    {
        string path = ExistingSettingsFile("{}");
        Assert.Throws<InvalidOperationException>(() => new JsonSettingsStore(path, null, new FailingFiles("ReadAllText", new InvalidOperationException())));
    }

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void 設定_壊れたファイルの退避に失敗_続行(Exception error)
    {
        string path = ExistingSettingsFile("{ 壊れた");
        var store = new JsonSettingsStore(path, null, new FailingFiles("Copy", error));
        Assert.Equal(1, store.Load<Sample>("a").Number);
    }

    [Fact]
    public void 設定_退避で想定外の例外_そのまま投げる()
    {
        string path = ExistingSettingsFile("{ 壊れた");
        Assert.Throws<InvalidOperationException>(() => new JsonSettingsStore(path, null, new FailingFiles("Copy", new InvalidOperationException())));
    }

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void 設定_書き出し失敗_エラーログで続行(Exception error)
    {
        string path = ExistingSettingsFile("{}");
        var logger = new RecordingLogger();
        var store = new JsonSettingsStore(path, logger, new FailingFiles("Move", error));
        store.Flush();
        Assert.Contains(logger.Messages, m => m.StartsWith("ERROR"));
    }

    [Fact]
    public void 設定_書き出しで想定外の例外_そのまま投げる()
    {
        string path = ExistingSettingsFile("{}");
        var store = new JsonSettingsStore(path, null, new FailingFiles("Move", new InvalidOperationException()));
        Assert.Throws<InvalidOperationException>(() => store.Flush());
    }

    private static string LogDir() => Path.Combine(Path.GetTempPath(), "msfaillog_" + Guid.NewGuid());

    private static readonly FakeTimeProvider Time = new(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero));

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void ログ_書き込み失敗_続行(Exception error)
    {
        var logger = new FileLogger(LogDir(), 7, Time, new FailingFiles("AppendAllText", error));
        logger.Info("書けない");
    }

    [Fact]
    public void ログ_書き込みで想定外の例外_そのまま投げる()
    {
        var logger = new FileLogger(LogDir(), 7, Time, new FailingFiles("AppendAllText", new InvalidOperationException()));
        Assert.Throws<InvalidOperationException>(() => logger.Info("x"));
    }

    [Theory]
    [MemberData(nameof(HandledErrors))]
    public void ログ_古いログの削除失敗_続行(Exception error)
    {
        string dir = LogDir();
        Directory.CreateDirectory(dir);
        string old = Path.Combine(dir, "20200101.log");
        File.WriteAllText(old, "古い");
        _ = new FileLogger(dir, 7, Time, new FailingFiles("Delete", error));
        Assert.True(File.Exists(old));
    }

    [Fact]
    public void ログ_削除で想定外の例外_そのまま投げる()
    {
        string dir = LogDir();
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "20200101.log"), "古い");
        Assert.Throws<InvalidOperationException>(() => new FileLogger(dir, 7, Time, new FailingFiles("Delete", new InvalidOperationException())));
    }
}

public class WindowPlacementValidatorAllCombinationTests
{
    /// <summary>
    /// 判定「saved is null || Width が NaN || Height が NaN || 画面幅 &lt;= 0 || 画面高さ &lt;= 0」の複数条件網羅（2^5 = 32通り）。
    /// saved が null のときは Width/Height を持てないため、条件2・3は「評価されない」組み合わせとして同じ入力で確かめる。
    /// </summary>
    public static IEnumerable<object[]> AllCombinations() =>
        Enumerable.Range(0, 32).Select(bits => new object[]
        {
            (bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0, (bits & 16) != 0,
        });

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void 全組み合わせ(bool isNull, bool widthNaN, bool heightNaN, bool widthZero, bool heightZero)
    {
        WindowPlacement? saved = isNull ? null : new WindowPlacement
        {
            Width = widthNaN ? double.NaN : 1000,
            Height = heightNaN ? double.NaN : 700,
        };
        bool anyTrue = isNull || widthNaN || heightNaN || widthZero || heightZero;
        WindowPlacement? result = WindowPlacementValidator.Validate(saved, 0, 0, widthZero ? 0 : 1920, heightZero ? 0 : 1080);
        Assert.Equal(anyTrue, result is null);
    }
}
