using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Tests.Download;
using MusicSoftware.Player.Tests.Separation;

namespace MusicSoftware.Player.Tests;

/// <summary>パート分離・YouTube 取り込みの前の空き容量の確認（Issue #183、データと容量テスト仕様書 3.14）。</summary>
public class PlayerFreeSpaceTests
{
    private const long MB = FreeSpaceCheck.MB;

    // ── パート分離 ──

    /// <summary>モデルあり・60 秒と報告する曲を用意する。</summary>
    private static SeparationFixture Ready()
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, 300, TimeSpan.FromSeconds(60));
        return f;
    }

    [Fact]
    public async Task 分離_足りないおそれがあり_いいえなら分離しない()
    {
        SeparationFixture f = Ready();
        f.FreeSpace.Free = 10 * MB;
        f.Dialogs.ConfirmResult = false;
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        string message = Assert.Single(f.Dialogs.ConfirmMessages);
        Assert.Contains("パート分離に使う量（目安）：100.9 MB", message);   // 60 秒 × 5 ファイル × 44100 × 2ch × 4 バイト
        Assert.Equal(SeparationFixture.SaveFolder, f.FreeSpace.Paths[0]);
        Assert.Empty(f.OpenedModels);
        Assert.False(vm.HasStems);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task 分離_足りないおそれがあっても_はいなら分離する()
    {
        SeparationFixture f = Ready();
        f.FreeSpace.Free = 10 * MB;
        f.Dialogs.ConfirmResult = true;
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Single(f.Dialogs.ConfirmMessages);
        Assert.True(vm.HasStems);
    }

    [Fact]
    public async Task 分離_足りるときは尋ねない()
    {
        SeparationFixture f = Ready();
        f.FreeSpace.Free = 10_000 * MB;
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(0, f.Dialogs.ConfirmCount);
        Assert.True(vm.HasStems);
    }

    [Fact]
    public void 分離_6パートは7ファイルぶんで見積もる()
    {
        SeparationFixture f = Ready();
        f.FreeSpace.Free = 10 * MB;
        f.Dialogs.ConfirmResult = false;
        using var vm = f.CreateViewModel();

        Assert.False(vm.ConfirmSeparationSpace(SeparationFixture.Song, StemLayout.Six));

        Assert.Contains("パート分離に使う量（目安）：141.3 MB", Assert.Single(f.Dialogs.ConfirmMessages));
    }

    [Fact]
    public void 分離_曲を開けなければ確かめずに進む()
    {
        SeparationFixture f = Ready();
        f.FreeSpace.Free = 1;
        f.OpenDecoderThrows = new InvalidDataException("壊れた曲");
        using var vm = f.CreateViewModel();

        Assert.True(vm.ConfirmSeparationSpace(SeparationFixture.Song, StemLayout.Four));

        Assert.Empty(f.FreeSpace.Paths);
        Assert.Contains(f.Logger.Messages, m => m.Contains("空き容量の見積もりのために曲を開けませんでした"));
    }

    // ── YouTube 取り込み ──

    [Theory]
    [InlineData(DownloadFormat.AudioM4a, 300L)]
    [InlineData(DownloadFormat.AudioMp3, 300L)]
    [InlineData(DownloadFormat.VideoMp4, 2048L)]
    public void 取り込み_形式ごとの目安(DownloadFormat format, long expectedMb)
    {
        Assert.Equal(expectedMb * MB, YouTubeImportViewModel.EstimatedBytes(format));
    }

    [Fact]
    public async Task 取り込み_足りないおそれがあり_いいえなら始めない()
    {
        var f = new YouTubeFixture();
        YouTubeImportViewModel vm = f.CreateReady();
        f.Player.FreeSpace.Free = 100 * MB;
        f.Player.Dialogs.ConfirmResult = false;

        await vm.DownloadAsync();

        Assert.Empty(f.Runner.Calls);
        Assert.False(vm.IsBusy);
        Assert.Equal(YouTubeFixture.DefaultFolder, f.Player.FreeSpace.Paths[0]);
        Assert.Contains("取り込みに使う量（目安）：300.0 MB", Assert.Single(f.Player.Dialogs.ConfirmMessages));
    }

    [Fact]
    public async Task 取り込み_足りるときは尋ねずに始める()
    {
        var f = new YouTubeFixture();
        YouTubeImportViewModel vm = f.CreateReady();
        f.Player.FreeSpace.Free = 10_000 * MB;

        await vm.DownloadAsync();

        Assert.Equal(0, f.Player.Dialogs.ConfirmCount);
        Assert.NotEmpty(f.Runner.Calls);
    }
}
