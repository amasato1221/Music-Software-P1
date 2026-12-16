using MusicSoftware.Core.FileOpen;

namespace MusicSoftware.Core.Tests.FileOpen;

/// <summary>Windows の関連付けの内容（FileAssociationPlan）と、ドロップされたファイルの分け方（DroppedFiles）。</summary>
public sealed class FileAssociationAndDropTests
{
    [Fact]
    public void Create_拡張子と種類と開くコマンドを書く()
    {
        IReadOnlyList<RegistryEntry> entries = FileAssociationPlan.Create(@"C:\Users\u\AppData\Local\MusicSoftwareP1\MusicSoftware.exe");
        Assert.Equal(
        [
            new RegistryEntry(".msproj", "", "MusicSoftwareP1.Project"),
            new RegistryEntry(@".msproj\OpenWithProgids", "MusicSoftwareP1.Project", ""),
            new RegistryEntry("MusicSoftwareP1.Project", "", "Music Software P1 の曲"),
            new RegistryEntry(@"MusicSoftwareP1.Project\DefaultIcon", "", "\"C:\\Users\\u\\AppData\\Local\\MusicSoftwareP1\\MusicSoftware.exe\",0"),
            new RegistryEntry(@"MusicSoftwareP1.Project\shell\open\command", "", "\"C:\\Users\\u\\AppData\\Local\\MusicSoftwareP1\\MusicSoftware.exe\" \"%1\""),
        ],
        entries);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("C:\\a\"b.exe")]
    public void Create_正しくない場所は受け付けない(string? path) =>
        Assert.ThrowsAny<ArgumentException>(() => FileAssociationPlan.Create(path!));

    [Theory]
    [InlineData(null, false)]
    [InlineData("OtherApp.Project", false)]
    [InlineData("MusicSoftwareP1.Project", true)]
    [InlineData("musicsoftwarep1.project", true)]
    public void ShouldDeleteExtensionKey_自分の種類のときだけ消す(string? current, bool expected) =>
        Assert.Equal(expected, FileAssociationPlan.ShouldDeleteExtensionKey(current));

    [Fact]
    public void ResolveLauncher_起動用の実行ファイルがあればそれを使う()
    {
        string app = Path.Combine("root", "MusicSoftwareP1", "current") + Path.DirectorySeparatorChar;
        string stub = Path.Combine("root", "MusicSoftwareP1", "MusicSoftware.exe");
        string current = Path.Combine(app, "MusicSoftware.exe");
        Assert.Equal(stub, FileAssociationPlan.ResolveLauncher(app, "MusicSoftware.exe", current, p => p == stub));
        Assert.Equal(current, FileAssociationPlan.ResolveLauncher(app, "MusicSoftware.exe", current, _ => false));
    }

    [Fact]
    public void ResolveLauncher_上のフォルダがなければ今の実行ファイル()
    {
        Assert.Equal("cur.exe", FileAssociationPlan.ResolveLauncher("", "MusicSoftware.exe", "cur.exe", _ => true));
        Assert.Throws<ArgumentNullException>(() => FileAssociationPlan.ResolveLauncher(null!, "a", "b", _ => true));
        Assert.Throws<ArgumentException>(() => FileAssociationPlan.ResolveLauncher("a", "", "b", _ => true));
        Assert.Throws<ArgumentException>(() => FileAssociationPlan.ResolveLauncher("a", "a", "", _ => true));
        Assert.Throws<ArgumentNullException>(() => FileAssociationPlan.ResolveLauncher("a", "a", "b", null!));
    }

    [Fact]
    public void Split_種類ごとに分けフォルダは中の音声を名前の順に入れる()
    {
        var folders = new Dictionary<string, string[]>
        {
            ["素材"] = ["素材/b.WAV", "素材/メモ.txt", "素材/A.mp3"],
        };
        DroppedFileSet set = DroppedFiles.Split(
            ["曲.msproj", "", "素材", "x.flac", "メモ.txt"],
            folders.ContainsKey,
            f => folders[f]);
        Assert.Equal(["曲.msproj"], set.Projects);
        Assert.Equal(["素材/A.mp3", "素材/b.WAV", "x.flac"], set.Audio);
        Assert.Equal(["メモ.txt"], set.Others);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void Split_読めないフォルダはその他に入れる(Type exceptionType)
    {
        DroppedFileSet set = DroppedFiles.Split(
            ["読めない"],
            _ => true,
            _ => throw (Exception)Activator.CreateInstance(exceptionType)!);
        Assert.Equal(["読めない"], set.Others);
        Assert.Empty(set.Audio);
    }

    [Fact]
    public void Split_null_は受け付けない()
    {
        Assert.Throws<ArgumentNullException>(() => DroppedFiles.Split(null!, _ => false, _ => []));
        Assert.Throws<ArgumentNullException>(() => DroppedFiles.Split([], null!, _ => []));
        Assert.Throws<ArgumentNullException>(() => DroppedFiles.Split([], _ => false, null!));
    }

    [Fact]
    public void Split_本物のファイルシステムでも分ける()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"drop-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        File.WriteAllText(Path.Combine(folder, "sub", "a.wav"), "");
        try
        {
            DroppedFileSet set = DroppedFiles.Split([folder, "b.msproj"]);
            Assert.Equal([Path.Combine(folder, "sub", "a.wav")], set.Audio);
            Assert.Equal(["b.msproj"], set.Projects);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void UnsupportedMessage_最初のファイル名を出す()
    {
        Assert.Equal("ここにはドロップできない種類のファイルです：メモ.txt",
            DroppedFileSet.UnsupportedMessage(new DroppedFileSet([], [], [Path.Combine("a", "メモ.txt"), "b.txt"])));
        Assert.Equal("ここにはドロップできない種類のファイルです：フォルダ",
            DroppedFileSet.UnsupportedMessage(new DroppedFileSet([], [], [Path.Combine("a", "フォルダ") + Path.DirectorySeparatorChar])));
        Assert.Equal("ここにはドロップできない種類のファイルです：曲.msproj",
            DroppedFileSet.UnsupportedMessage(new DroppedFileSet(["曲.msproj"], [], ["b.txt"])));
        Assert.Equal("ドロップされたファイルがありません", DroppedFileSet.UnsupportedMessage(new DroppedFileSet([], ["a.wav"], [])));
        Assert.Throws<ArgumentNullException>(() => DroppedFileSet.UnsupportedMessage(null!));
    }
}
