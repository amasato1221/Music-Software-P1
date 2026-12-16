using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.Util;

namespace MusicSoftware.Core.Tests;

public class UpdateCoordinatorTests
{
    private static readonly UpdateCheckResult NewVersion = new("0.2.0", "## 変更点\n- 新機能");

    /// <summary>判定「!manual &amp;&amp; !autoUpdateEnabled」の複数条件網羅（4通り）。</summary>
    [Theory]
    [InlineData(false, false, UpdateState.Disabled)]   // 自動・OFF → 確認しない
    [InlineData(false, true, UpdateState.UpToDate)]    // 自動・ON → 確認する
    [InlineData(true, false, UpdateState.UpToDate)]    // 手動・OFF → 確認する
    [InlineData(true, true, UpdateState.UpToDate)]     // 手動・ON → 確認する
    public async Task 手動か自動か_設定ONOFF_の組み合わせ(bool manual, bool enabled, UpdateState expected)
    {
        var client = new FakeUpdateClient();
        var c = new UpdateCoordinator(client);
        Assert.Equal(expected, await c.CheckAndDownloadAsync(manual, enabled));
        Assert.Equal(expected == UpdateState.Disabled ? 0 : 1, client.CheckCount);
    }

    [Fact]
    public async Task 未インストール_確認しない()
    {
        var client = new FakeUpdateClient { IsInstalled = false };
        var c = new UpdateCoordinator(client);
        Assert.Equal(UpdateState.NotInstalled, await c.CheckAndDownloadAsync(false, true));
        Assert.Equal(0, client.CheckCount);
        Assert.Equal("開発版のため自動更新は無効です", c.StatusText);
    }

    [Fact]
    public async Task 新しい版あり_ダウンロードして準備完了_進捗は0から100に丸める()
    {
        var client = new FakeUpdateClient { Result = NewVersion, ProgressSteps = new[] { -5, 50, 120 } };
        var c = new UpdateCoordinator(client);
        var progress = new List<int>();
        c.StateChanged += (_, _) => progress.Add(c.Progress);
        Assert.Equal(UpdateState.ReadyToApply, await c.CheckAndDownloadAsync(false, true));
        Assert.Contains(0, progress);
        Assert.Contains(50, progress);
        Assert.Contains(100, progress);
        Assert.Equal("0.2.0", c.Available!.Version);
        Assert.Contains("0.2.0", c.StatusText);
        Assert.Equal("0.1.0", c.CurrentVersion);
    }

    [Fact]
    public async Task 確認で失敗_Failed_メッセージ()
    {
        var client = new FakeUpdateClient { CheckException = new HttpRequestException("つながらない") };
        var c = new UpdateCoordinator(client);
        Assert.Equal(UpdateState.Failed, await c.CheckAndDownloadAsync(true, true));
        Assert.Equal("つながらない", c.ErrorMessage);
        Assert.Contains("失敗", c.StatusText);
    }

    [Fact]
    public async Task ダウンロードで失敗_Failed()
    {
        var client = new FakeUpdateClient { Result = NewVersion, DownloadException = new IOException("ディスク") };
        var c = new UpdateCoordinator(client);
        Assert.Equal(UpdateState.Failed, await c.CheckAndDownloadAsync(true, true));
    }

    [Fact]
    public async Task 中断_Cancelled()
    {
        var client = new FakeUpdateClient { Result = NewVersion };
        var c = new UpdateCoordinator(client);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Equal(UpdateState.Cancelled, await c.CheckAndDownloadAsync(true, true, cts.Token));
        Assert.Equal("更新の確認を中断しました", c.StatusText);
    }

    [Fact]
    public async Task 中断要求がないのに中断例外_Failed扱い()
    {
        var client = new FakeUpdateClient { CheckException = new OperationCanceledException("タイムアウト") };
        var c = new UpdateCoordinator(client);
        Assert.Equal(UpdateState.Failed, await c.CheckAndDownloadAsync(true, true));
    }

    /// <summary>判定「State が ReadyToApply か Applying || 実行中（ロックが取れない）」の各条件。</summary>
    [Fact]
    public async Task 準備完了後に再確認_何もしない()
    {
        var client = new FakeUpdateClient { Result = NewVersion };
        var c = new UpdateCoordinator(client);
        await c.CheckAndDownloadAsync(true, true);
        Assert.Equal(UpdateState.ReadyToApply, await c.CheckAndDownloadAsync(true, true));
        Assert.Equal(1, client.CheckCount);
    }

    [Fact]
    public async Task 適用中に再確認_何もしない()
    {
        var client = new FakeUpdateClient { Result = NewVersion };
        var c = new UpdateCoordinator(client);
        await c.CheckAndDownloadAsync(true, true);
        c.OnAppExit(restart: true);
        Assert.Equal(UpdateState.Applying, await c.CheckAndDownloadAsync(true, true));
        Assert.Equal(1, client.CheckCount);
    }

    [Fact]
    public async Task 確認中に重ねて確認_後の方は何もしない()
    {
        var gate = new TaskCompletionSource();
        var client = new FakeUpdateClient { CheckGate = gate };
        var c = new UpdateCoordinator(client);
        Task<UpdateState> first = c.CheckAndDownloadAsync(true, true);
        Assert.Equal(UpdateState.Checking, await c.CheckAndDownloadAsync(true, true));
        gate.SetResult();
        Assert.Equal(UpdateState.UpToDate, await first);
        Assert.Equal(1, client.CheckCount);
    }

    /// <summary>判定「準備完了か」×「再起動するか」の組み合わせ（複数条件網羅）。</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task 終了時_準備完了なら終了後に適用を予約_再起動は指定どおり(bool ready, bool restart)
    {
        var client = new FakeUpdateClient { Result = ready ? NewVersion : null };
        var c = new UpdateCoordinator(client);
        await c.CheckAndDownloadAsync(true, true);
        UpdateState before = c.State;

        Assert.Equal(ready, c.OnAppExit(restart));

        Assert.Equal(ready ? 1 : 0, client.ApplyOnExitCount);
        Assert.Equal(ready ? restart : null, client.LastApplyOnExitRestart);
        Assert.Equal(0, client.ApplyAndRestartCount);   // 終了処理を通らない「すぐ再起動」は使わない
        Assert.Equal(ready && restart ? UpdateState.Applying : before, c.State);
    }

    [Fact]
    public async Task 終了時_引数なしは再起動しない()
    {
        var client = new FakeUpdateClient { Result = NewVersion };
        var c = new UpdateCoordinator(client);
        Assert.False(c.OnAppExit());
        await c.CheckAndDownloadAsync(true, true);
        Assert.True(c.OnAppExit());
        Assert.Equal(1, client.ApplyOnExitCount);
        Assert.False(client.LastApplyOnExitRestart);
        Assert.Equal(UpdateState.ReadyToApply, c.State);
    }

    [Fact]
    public async Task 終了時に再起動_適用中の説明になる()
    {
        var c = new UpdateCoordinator(new FakeUpdateClient { Result = NewVersion });
        await c.CheckAndDownloadAsync(true, true);
        c.OnAppExit(restart: true);
        Assert.Contains("再起動", c.StatusText);
    }

    [Fact]
    public void 状態の説明_全状態()
    {
        var c = new UpdateCoordinator(new FakeUpdateClient());
        Assert.Equal(string.Empty, c.StatusText); // Idle
        foreach (UpdateState s in Enum.GetValues<UpdateState>())
        {
            typeof(UpdateCoordinator).GetProperty(nameof(UpdateCoordinator.State))!.SetValue(c, s);
            Assert.NotNull(c.StatusText);
        }

        typeof(UpdateCoordinator).GetProperty(nameof(UpdateCoordinator.State))!.SetValue(c, UpdateState.Disabled);
        Assert.Equal(string.Empty, c.StatusText);
        typeof(UpdateCoordinator).GetProperty(nameof(UpdateCoordinator.State))!.SetValue(c, UpdateState.Checking);
        Assert.Equal("更新を確認しています…", c.StatusText);
        typeof(UpdateCoordinator).GetProperty(nameof(UpdateCoordinator.State))!.SetValue(c, UpdateState.Downloading);
        Assert.Contains("ダウンロード中", c.StatusText);
        typeof(UpdateCoordinator).GetProperty(nameof(UpdateCoordinator.State))!.SetValue(c, UpdateState.UpToDate);
        Assert.Equal("最新版を使用しています", c.StatusText);
    }

    [Fact]
    public void 引数null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new UpdateCoordinator(null!));
    }
}

public class VersionFormatterTests
{
    [Theory]
    [InlineData("0.1.0+abc123", "0.1.0")]
    [InlineData("1.2.3", "1.2.3")]
    public void 情報版数あり(string info, string expected)
    {
        Assert.Equal(expected, VersionFormatter.Format(info, new Version(9, 9, 9)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void 情報版数なし_アセンブリ版数を使う(string? info)
    {
        Assert.Equal("1.2.3", VersionFormatter.Format(info, new Version(1, 2, 3, 4)));
        Assert.Equal("1.2.0", VersionFormatter.Format(info, new Version(1, 2)));
    }

    [Fact]
    public void どちらもない_000()
    {
        Assert.Equal("0.0.0", VersionFormatter.Format(null, null));
    }
}
