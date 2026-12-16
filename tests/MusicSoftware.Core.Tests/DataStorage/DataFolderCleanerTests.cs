using MusicSoftware.Core.DataStorage;

namespace MusicSoftware.Core.Tests.DataStorage;

public class DataFolderCleanerTests
{
    [Fact]
    public void フォルダなし_何もしない()
    {
        Assert.Equal(new CleanResult(0, 0, 0), DataFolderCleaner.DeleteContents(Path.Combine(Path.GetTempPath(), "none_" + Guid.NewGuid())));
    }

    [Fact]
    public void 中身を消してフォルダは残す_空になった下のフォルダも消す()
    {
        using var temp = new TempFolder();
        temp.File("a.onnx", 100);
        temp.File(Path.Combine("sub", "b.onnx"), 50);

        CleanResult result = DataFolderCleaner.DeleteContents(temp.Path);

        Assert.Equal(new CleanResult(2, 0, 150), result);
        Assert.True(Directory.Exists(temp.Path));
        Assert.Empty(Directory.EnumerateFileSystemEntries(temp.Path));
    }

    [Fact]
    public void 残すファイルは消さず_そのフォルダも残る()
    {
        using var temp = new TempFolder();
        string keep = temp.File(Path.Combine("sub", "today.log"), 10);
        temp.File("old.log", 20);

        CleanResult result = DataFolderCleaner.DeleteContents(temp.Path, p => p == keep);

        Assert.Equal(new CleanResult(1, 0, 20), result);
        Assert.True(File.Exists(keep));
    }

    [Fact]
    public void リンクは消さず先もたどらない()
    {
        using var temp = new TempFolder();
        using var outside = new TempFolder();
        string target = outside.File("keep.bin", 10);
        if (!TempFolder.TryLink(temp.Sub("link"), outside.Path))
        {
            return; // リンクを作れない環境（権限なし）では確かめられない
        }

        CleanResult result = DataFolderCleaner.DeleteContents(temp.Path);

        Assert.Equal(new CleanResult(0, 0, 0), result);
        Assert.True(File.Exists(target));
    }

    [Fact]
    public void 消せないファイル_読めないフォルダ_消せない空のフォルダは数えて続ける()
    {
        using var temp = new TempFolder();
        temp.File("busy.bin", 10);
        temp.File("ok.bin", 30);
        temp.File(Path.Combine("locked", "x.bin"), 10);
        Directory.CreateDirectory(temp.Sub("empty"));
        var ops = new DataFileOps
        {
            List = d => d.Name == "locked" ? throw new IOException() : d.EnumerateFileSystemInfos().ToList(),
            DeleteFile = f =>
            {
                if (f.Name == "busy.bin")
                {
                    throw new IOException("使用中");
                }

                f.Delete();
            },
            DeleteDirectory = _ => throw new UnauthorizedAccessException(),
        };

        CleanResult result = DataFolderCleaner.DeleteContents(temp.Path, null, ops);

        Assert.Equal(new CleanResult(1, 2, 30), result);
        Assert.True(Directory.Exists(temp.Sub("empty")));
    }

    [Fact]
    public void 空のパス_例外()
    {
        Assert.Throws<ArgumentException>(() => DataFolderCleaner.DeleteContents(""));
    }
}
