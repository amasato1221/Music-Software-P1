using MusicSoftware.Core.DataStorage;

namespace MusicSoftware.Core.Tests.DataStorage;

public class FolderUsageTests
{
    [Fact]
    public void フォルダなし_なし()
    {
        FolderUsage usage = FolderUsageCalculator.Measure(Path.Combine(Path.GetTempPath(), "none_" + Guid.NewGuid()));

        Assert.False(usage.Exists);
        Assert.Equal("なし", usage.Describe());
    }

    [Fact]
    public void 空のフォルダ_あるが0ファイルでなし()
    {
        using var temp = new TempFolder();

        FolderUsage usage = FolderUsageCalculator.Measure(temp.Path);

        Assert.True(usage.Exists);
        Assert.Equal(0, usage.Files);
        Assert.Equal("なし", usage.Describe());
    }

    [Fact]
    public void 下のフォルダまで数える_除くフォルダは数えない()
    {
        using var temp = new TempFolder();
        temp.File("a.wav", 100);
        temp.File(Path.Combine("sub", "b.wav"), 2000);
        temp.File(Path.Combine("skip", "c.wav"), 5000);

        FolderUsage all = FolderUsageCalculator.Measure(temp.Path);
        FolderUsage excluded = FolderUsageCalculator.Measure(temp.Path, new[] { temp.Sub("skip") + Path.DirectorySeparatorChar });

        Assert.Equal(new FolderUsage(true, 7100, 3), all);
        Assert.Equal(new FolderUsage(true, 2100, 2), excluded);
        Assert.Equal("2.1 KB（2 ファイル）", excluded.Describe());
    }

    [Fact]
    public void リンクの先はたどらない()
    {
        using var temp = new TempFolder();
        using var outside = new TempFolder();
        outside.File("big.bin", 9000);
        temp.File("a.bin", 10);
        if (!TempFolder.TryLink(temp.Sub("link"), outside.Path))
        {
            return; // リンクを作れない環境（権限なし）では確かめられない
        }

        FolderUsage usage = FolderUsageCalculator.Measure(temp.Path);

        Assert.Equal(new FolderUsage(true, 10, 1), usage);
    }

    [Fact]
    public void 読めないフォルダは飛ばして続ける()
    {
        using var temp = new TempFolder();
        temp.File("a.bin", 10);
        temp.File(Path.Combine("locked", "b.bin"), 10);
        var ops = new DataFileOps
        {
            List = d => d.Name == "locked" ? throw new UnauthorizedAccessException() : d.EnumerateFileSystemInfos().ToList(),
        };

        FolderUsage usage = FolderUsageCalculator.Measure(temp.Path, null, CancellationToken.None, ops);

        Assert.Equal(new FolderUsage(true, 10, 1), usage);
    }

    [Fact]
    public void 取り消し_例外()
    {
        using var temp = new TempFolder();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => FolderUsageCalculator.Measure(temp.Path, null, cts.Token));
    }

    [Fact]
    public void 空のパス_例外()
    {
        Assert.Throws<ArgumentException>(() => FolderUsageCalculator.Measure(" "));
    }

    [Theory]
    [InlineData(-5, "0 バイト")]
    [InlineData(0, "0 バイト")]
    [InlineData(1023, "1023 バイト")]
    [InlineData(1024, "1.0 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1024L * 1024, "1.0 MB")]
    [InlineData(1024L * 1024 * 1024 * 3 / 2, "1.5 GB")]
    [InlineData(1024L * 1024 * 1024 * 1024, "1.0 TB")]
    [InlineData(1024L * 1024 * 1024 * 1024 * 2048, "2048.0 TB")]
    public void ByteSize_単位と小数1桁(long bytes, string expected)
    {
        Assert.Equal(expected, ByteSize.Format(bytes));
    }

    [Fact]
    public void IsUnder_同じ場所_中_外()
    {
        string root = FolderUsageCalculator.Normalize("/x/a");

        Assert.True(FolderUsageCalculator.IsUnder(root, root));
        Assert.True(FolderUsageCalculator.IsUnder(FolderUsageCalculator.Normalize("/x/a/b"), root));
        Assert.False(FolderUsageCalculator.IsUnder(FolderUsageCalculator.Normalize("/x/ab"), root));
    }

    [Fact]
    public void 空き容量_あるフォルダ_ないフォルダは親で調べる_空は分からない()
    {
        using var temp = new TempFolder();

        Assert.True(DriveFreeSpace.Of(temp.Path) > 0);
        Assert.True(DriveFreeSpace.Of(temp.Sub(Path.Combine("まだない", "フォルダ"))) > 0);
        Assert.Null(DriveFreeSpace.Of(""));
        Assert.Null(DriveFreeSpace.Of("bad\0path"));
    }

    [Fact]
    public void 空き容量_ドライブの準備ができていない_分からない_あるところまでの親で調べる()
    {
        using var temp = new TempFolder();
        var asked = new List<string>();

        long? notReady = DriveFreeSpace.Of(temp.Sub("x"), f =>
        {
            asked.Add(f);
            return (false, 0);
        });
        long? ready = DriveFreeSpace.Of(temp.Path, _ => (true, 42));

        Assert.Null(notReady);
        Assert.Equal(new[] { Path.GetFullPath(temp.Path) }, asked);
        Assert.Equal(42, ready);
    }
}
