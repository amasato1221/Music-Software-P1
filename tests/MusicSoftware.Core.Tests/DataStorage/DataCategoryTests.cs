using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Platform;

namespace MusicSoftware.Core.Tests.DataStorage;

public class DataCategoryTests
{
    private static string Folder(Environment.SpecialFolder f) => f switch
    {
        Environment.SpecialFolder.ApplicationData => "/w/roaming",
        Environment.SpecialFolder.LocalApplicationData => "/w/local",
        Environment.SpecialFolder.MyMusic => "/w/music",
        Environment.SpecialFolder.UserProfile => "/home/u",
        _ => "/w/other",
    };

    [Fact]
    public void Windows_8種類が決まった順と場所_削除できるのはAIモデルとログだけ()
    {
        IReadOnlyList<DataCategory> all = DataCategories.Create(AppPaths.Create(OsKind.Windows, Folder));

        Assert.Equal(
            new[] { "recordings", "downloads", "stems", "phone", "models", "autosave", "logs", "settings" },
            all.Select(c => c.Id));
        Assert.Equal(Path.Combine("/w/music", "MusicSoftwareP1", "録音"), all[0].Folder);
        Assert.Equal(Path.Combine("/w/local", "MusicSoftwareP1", "models"), all[4].Folder);
        Assert.Equal(Path.Combine("/w/local", "MusicSoftwareP1", "logs"), all[6].Folder);
        Assert.Equal(Path.Combine("/w/roaming", "MusicSoftwareP1"), all[7].Folder);
        Assert.Equal(new[] { "models", "logs" }, all.Where(c => c.CanDelete).Select(c => c.Id));
        Assert.All(all, c => Assert.False(string.IsNullOrWhiteSpace(c.Name + c.Description)));
    }

    [Fact]
    public void 引数なし_例外()
    {
        Assert.Throws<ArgumentNullException>(() => DataCategories.Create(null!));
        DataCategory c = new("a", "a", "/a", "", false);
        Assert.Throws<ArgumentNullException>(() => DataCategories.NestedFoldersOf(null!, c));
        Assert.Throws<ArgumentNullException>(() => DataCategories.NestedFoldersOf(new[] { c }, null!));
    }

    [Fact]
    public void Mac_設定のフォルダの中にあるAIモデルと自動保存を二重に数えない()
    {
        IReadOnlyList<DataCategory> all = DataCategories.Create(AppPaths.Create(OsKind.MacOS, Folder));
        DataCategory settings = all.Single(c => c.Id == DataCategories.Settings);

        IReadOnlyList<string> nested = DataCategories.NestedFoldersOf(all, settings);

        Assert.Equal(2, nested.Count);
        Assert.Contains(nested, f => f.EndsWith(Path.Combine("local", "models"), StringComparison.Ordinal));
        Assert.Contains(nested, f => f.EndsWith(Path.Combine("local", "autosave"), StringComparison.Ordinal));
    }

    [Fact]
    public void Windows_ほかの種類を中に持たない種類は除くものなし()
    {
        IReadOnlyList<DataCategory> all = DataCategories.Create(AppPaths.Create(OsKind.Windows, Folder));

        Assert.All(all, c => Assert.Empty(DataCategories.NestedFoldersOf(all, c)));
    }

    [Fact]
    public void 同じ場所や名前の頭だけ同じフォルダは中とみなさない()
    {
        var a = new DataCategory("a", "a", "/x/data", "", false);
        var same = new DataCategory("b", "b", "/x/data", "", false);
        var prefix = new DataCategory("c", "c", "/x/data2", "", false);
        var child = new DataCategory("d", "d", "/x/data/child", "", false);

        IReadOnlyList<string> nested = DataCategories.NestedFoldersOf(new[] { a, same, prefix, child }, a);

        Assert.Equal(new[] { FolderUsageCalculator.Normalize("/x/data/child") }, nested);
    }
}
