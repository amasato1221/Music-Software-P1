using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests;

public class PlaylistSinkProxyTests
{
    [Fact]
    public void 転送先なし_ステータスに準備中と表示()
    {
        var status = new RecordingStatus();
        var proxy = new PlaylistSinkProxy(status);
        proxy.Enqueue(new[] { "a.mp3" }, true);
        Assert.Single(status.Messages);
        Assert.Contains("準備中", status.Messages[0]);
    }

    [Fact]
    public void 転送先あり_転送される()
    {
        var status = new RecordingStatus();
        var sink = new RecordingSink();
        var proxy = new PlaylistSinkProxy(status) { Target = sink };
        proxy.Enqueue(new[] { "a.mp3", "b.wav" }, false);
        Assert.Empty(status.Messages);
        Assert.Equal(new[] { "a.mp3", "b.wav" }, sink.Calls[0].Files);
        Assert.False(sink.Calls[0].PlayNow);
    }

    [Fact]
    public void 引数null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PlaylistSinkProxy(null!));
        Assert.Throws<ArgumentNullException>(() => new PlaylistSinkProxy(new RecordingStatus()).Enqueue(null!, true));
    }
}

public class TextFileStoreTests
{
    [Fact]
    public void 書いて読む_同じ内容でBOMなし()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
        var store = new TextFileStore();
        Assert.False(store.Exists(path));
        store.WriteAllText(path, "日本語テキスト");
        Assert.True(store.Exists(path));
        Assert.Equal("日本語テキスト", store.ReadAllText(path));
        Assert.NotEqual(0xEF, File.ReadAllBytes(path)[0]);
        File.Delete(path);
    }
}

public class NullLoggerTests
{
    [Fact]
    public void 何を呼んでも例外にならない()
    {
        NullLogger.Instance.Info("a");
        NullLogger.Instance.Warn("b");
        NullLogger.Instance.Error("c", new Exception());
    }
}

public class FileLoggerTests
{
    private static string NewDir() => Path.Combine(Path.GetTempPath(), "mslog_" + Guid.NewGuid());

    [Fact]
    public void 書き込み_日付のファイルに追記される()
    {
        string dir = NewDir();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero));
        var logger = new FileLogger(dir, 7, time);
        logger.Info("情報");
        logger.Warn("警告");
        logger.Error("エラー", new InvalidOperationException("詳細"));
        string path = Path.Combine(dir, "20261207.log");
        Assert.Equal(path, logger.CurrentFilePath);
        string text = File.ReadAllText(path);
        Assert.Contains("[INFO] 情報", text);
        Assert.Contains("[WARN] 警告", text);
        Assert.Contains("[ERROR] エラー", text);
        Assert.Contains("詳細", text);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void 起動時_保持日数を過ぎたログだけ消す()
    {
        string dir = NewDir();
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "20261129.log"), "古い");      // 8日前 → 消す
        File.WriteAllText(Path.Combine(dir, "20261130.log"), "境界");      // 7日前 → 残す
        File.WriteAllText(Path.Combine(dir, "memo.log"), "日付でない");     // 名前が日付でない → 残す
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero));
        _ = new FileLogger(dir, 7, time);
        Assert.False(File.Exists(Path.Combine(dir, "20261129.log")));
        Assert.True(File.Exists(Path.Combine(dir, "20261130.log")));
        Assert.True(File.Exists(Path.Combine(dir, "memo.log")));
        Directory.Delete(dir, true);
    }

    [Fact]
    public void 書き込み失敗_例外にならない()
    {
        string dir = NewDir();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero));
        var logger = new FileLogger(dir, 7, time);
        // ログファイルと同じ名前のフォルダを作り、書けないようにする
        Directory.CreateDirectory(logger.CurrentFilePath);
        logger.Info("書けない");
        Directory.Delete(dir, true);
    }

    [Fact]
    public void 消せないログ_例外にならない()
    {
        if (!OperatingSystem.IsWindows())
        {
            // 使用中のファイルを消せないのは Windows の動作のため、それ以外では確認しない
            return;
        }

        string dir = NewDir();
        Directory.CreateDirectory(dir);
        string old = Path.Combine(dir, "20200101.log");
        File.WriteAllText(old, "古い");
        using (File.Open(old, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            _ = new FileLogger(dir, 7, new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero)));
        }

        Assert.True(File.Exists(old));
        Directory.Delete(dir, true);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void フォルダが空_例外(string dir)
    {
        Assert.Throws<ArgumentException>(() => new FileLogger(dir));
    }

    [Fact]
    public void 時刻を省略_システム時刻で動く()
    {
        string dir = NewDir();
        var logger = new FileLogger(dir);
        logger.Info("a");
        Assert.True(File.Exists(logger.CurrentFilePath));
        Directory.Delete(dir, true);
    }
}
