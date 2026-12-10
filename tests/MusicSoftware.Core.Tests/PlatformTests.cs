using MusicSoftware.Core.Platform;

namespace MusicSoftware.Core.Tests;

/// <summary>OS の判別と保存場所のテスト。</summary>
public class PlatformTests
{
    /// <summary>判定「Windows か」「macOS か」の複数条件網羅（4通り）</summary>
    [Theory]
    [InlineData(true, false, OsKind.Windows)]
    [InlineData(true, true, OsKind.Windows)]
    [InlineData(false, true, OsKind.MacOS)]
    [InlineData(false, false, OsKind.Other)]
    public void OSの種類を決める(bool isWindows, bool isMacOS, OsKind expected)
    {
        Assert.Equal(expected, OsInfo.Detect(isWindows, isMacOS));
    }

    [Fact]
    public void 今のOSは_実行中のOSと一致する()
    {
        Assert.Equal(OsInfo.Detect(OperatingSystem.IsWindows(), OperatingSystem.IsMacOS()), OsInfo.Current);
    }

    [Theory]
    [InlineData(OsKind.Windows)]
    [InlineData(OsKind.Other)]
    public void WindowsとLinuxの保存場所は_今までと同じ(OsKind os)
    {
        AppPaths paths = AppPaths.Create(os, FakeFolder);

        Assert.Equal(Path.Combine("ApplicationData", "MusicSoftwareP1"), paths.RoamingData);
        Assert.Equal(Path.Combine("LocalApplicationData", "MusicSoftwareP1"), paths.LocalData);
        Assert.Equal(Path.Combine("LocalApplicationData", "MusicSoftwareP1", "logs"), paths.Logs);
        Assert.Equal(Path.Combine("MyMusic", "MusicSoftwareP1"), paths.Music);
    }

    [Fact]
    public void Macの保存場所は_Macの決まりに合わせる()
    {
        AppPaths paths = AppPaths.Create(OsKind.MacOS, FakeFolder);

        string support = Path.Combine("UserProfile", "Library", "Application Support", "MusicSoftwareP1");
        Assert.Equal(support, paths.RoamingData);
        Assert.Equal(Path.Combine(support, "local"), paths.LocalData);
        Assert.Equal(Path.Combine("UserProfile", "Library", "Logs", "MusicSoftwareP1"), paths.Logs);
        Assert.Equal(Path.Combine("UserProfile", "Music", "MusicSoftwareP1"), paths.Music);
    }

    [Fact]
    public void 今の保存場所は_今のOSの決まりで作る()
    {
        AppPaths expected = AppPaths.Create(OsInfo.Current, Environment.GetFolderPath);
        Assert.Equal(expected.RoamingData, AppPaths.Current.RoamingData);
        Assert.Equal(expected.Music, AppPaths.Current.Music);
    }

    [Fact]
    public void フォルダを返す関数がなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => AppPaths.Create(OsKind.Windows, null!));
    }

    [Fact]
    public void ファイル操作を使えない環境では_見せるは何もせず_ごみ箱は例外()
    {
        IDesktopShell shell = UnsupportedDesktopShell.Instance;
        shell.Reveal("どこか");
        Assert.Throws<NotSupportedException>(() => shell.MoveToTrash("どこか"));
    }

    private static string FakeFolder(Environment.SpecialFolder folder) => folder.ToString();
}
