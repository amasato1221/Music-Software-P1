using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests.AudioTracks;

/// <summary>
/// 音声クリップのファイルを探す処理（Issue #109、詳細設計 6.10.3）のテスト。
/// 探す順：①保存されていた絶対パス ②相対パス ③曲ファイルと同じフォルダ ④「曲名_素材」フォルダ。
/// </summary>
public sealed class ClipFileLocatorTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string ProjectPath => _dir.File("曲.msproj");

    private static SequencerProject ProjectWith(params AudioClipRegion[] clips)
    {
        var project = SequencerProject.CreateDefault();
        var audio = new SequencerTrack { Name = "音声", Kind = TrackKind.Audio };
        audio.Clips.AddRange(clips);
        project.Tracks.Add(audio);
        return project;
    }

    private string Touch(string relative)
    {
        string path = Path.Combine(_dir.Path, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    // ───────── フォルダ・ファイル名 ─────────

    [Fact]
    public void 曲ファイルのフォルダと素材フォルダ()
    {
        Assert.Equal(_dir.Path, ClipFileLocator.ProjectFolderOf(ProjectPath));
        Assert.Equal(Path.Combine(_dir.Path, "曲_素材"), ClipFileLocator.AssetFolderOf(ProjectPath));

        // ドライブの直下（親フォルダがない）：そのまま
        string root = Path.GetPathRoot(_dir.Path)!;
        Assert.Equal(root, ClipFileLocator.ProjectFolderOf(root));

        Assert.Throws<ArgumentNullException>(() => ClipFileLocator.ProjectFolderOf(null!));
        Assert.Throws<ArgumentException>(() => ClipFileLocator.ProjectFolderOf(" "));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    [InlineData("a.wav", "a.wav")]
    [InlineData(@"C:\Users\me\曲_素材\kick.wav", "kick.wav")]
    [InlineData("/Users/me/kick.wav", "kick.wav")]
    [InlineData(@"x\y/z.wav", "z.wav")]
    [InlineData(@"x/y\z.wav", "z.wav")]
    public void ファイル名は両方の区切りで取り出す(string? path, string expected) =>
        Assert.Equal(expected, ClipFileLocator.FileNameOf(path));

    // ───────── 相対パス ─────────

    [Fact]
    public void 相対パスを作る()
    {
        Assert.Equal("a.wav", ClipFileLocator.MakeRelative(ProjectPath, _dir.File("a.wav")));
        Assert.Equal("曲_素材/a.wav", ClipFileLocator.MakeRelative(ProjectPath, Path.Combine(_dir.Path, "曲_素材", "a.wav")));
        Assert.Equal("../a.wav", ClipFileLocator.MakeRelative(ProjectPath, Path.Combine(Path.GetDirectoryName(_dir.Path)!, "a.wav")));
        Assert.Throws<ArgumentException>(() => ClipFileLocator.MakeRelative(ProjectPath, ""));
        Assert.Throws<ArgumentNullException>(() => ClipFileLocator.MakeRelative(ProjectPath, null!));
    }

    [Fact]
    public void 別のドライブは相対で表せない()
    {
        // ドライブが分かれるのは Windows だけ（CI の windows-latest で確かめる）
        if (OperatingSystem.IsWindows())
        {
            Assert.Null(ClipFileLocator.MakeRelative(@"C:\曲\曲.msproj", @"Z:\素材\a.wav"));
        }
    }

    [Fact]
    public void 相対パスから戻す()
    {
        Assert.Equal(Path.Combine(_dir.Path, "曲_素材", "a.wav"), ClipFileLocator.FromRelative(ProjectPath, "曲_素材/a.wav"));
        Assert.Equal(Path.Combine(_dir.Path, "曲_素材", "a.wav"), ClipFileLocator.FromRelative(ProjectPath, @"曲_素材\a.wav"));
        Assert.Equal(Path.Combine(Path.GetDirectoryName(_dir.Path)!, "a.wav"), ClipFileLocator.FromRelative(ProjectPath, "../a.wav"));
        Assert.Throws<ArgumentException>(() => ClipFileLocator.FromRelative(ProjectPath, " "));
    }

    // ───────── 探す場所 ─────────

    [Fact]
    public void 探す場所の順番()
    {
        Assert.Throws<ArgumentNullException>(() => ClipFileLocator.Candidates(null!, ProjectPath));
        var clip = new AudioClipRegion(@"C:\元\kick.wav", 0, 1) { RelativePath = "音/kick.wav" };

        // 曲ファイルの場所が分からない（未保存）：絶対パスだけ
        Assert.Equal(new[] { @"C:\元\kick.wav" }, ClipFileLocator.Candidates(clip, null));
        Assert.Equal(new[] { @"C:\元\kick.wav" }, ClipFileLocator.Candidates(clip, " "));

        // 絶対パス → 相対パス → 同じフォルダ → 素材フォルダ
        Assert.Equal(
            new[]
            {
                @"C:\元\kick.wav",
                Path.Combine(_dir.Path, "音", "kick.wav"),
                _dir.File("kick.wav"),
                Path.Combine(_dir.Path, "曲_素材", "kick.wav"),
            },
            ClipFileLocator.Candidates(clip, ProjectPath));

        // 相対パスがない（古いファイル）
        clip.RelativePath = null;
        Assert.Equal(3, ClipFileLocator.Candidates(clip, ProjectPath).Count);
        clip.RelativePath = " ";
        Assert.Equal(3, ClipFileLocator.Candidates(clip, ProjectPath).Count);

        // 同じ場所は1回だけ（絶対パスが曲と同じフォルダ）
        var same = new AudioClipRegion(_dir.File("kick.wav"), 0, 1) { RelativePath = "kick.wav" };
        Assert.Equal(new[] { _dir.File("kick.wav"), Path.Combine(_dir.Path, "曲_素材", "kick.wav") }, ClipFileLocator.Candidates(same, ProjectPath));

        // 場所が空：ファイル名で探せないので相対パスだけ
        var empty = new AudioClipRegion { FilePath = "", RelativePath = "a.wav" };
        Assert.Equal(new[] { _dir.File("a.wav") }, ClipFileLocator.Candidates(empty, ProjectPath));
        Assert.Empty(ClipFileLocator.Candidates(new AudioClipRegion(), null));
    }

    [Fact]
    public void 見つかる場所を返す()
    {
        var clip = new AudioClipRegion(@"C:\元\kick.wav", 0, 1);
        Assert.Null(ClipFileLocator.Resolve(clip, ProjectPath));
        string inAssets = Touch(Path.Combine("曲_素材", "kick.wav"));
        Assert.Equal(inAssets, ClipFileLocator.Resolve(clip, ProjectPath));
        string inSame = Touch("kick.wav");
        Assert.Equal(inSame, ClipFileLocator.Resolve(clip, ProjectPath));

        // ファイルがあるかの判定を差し替えられる
        Assert.Equal(@"C:\元\kick.wav", ClipFileLocator.Resolve(clip, ProjectPath, _ => true));
        Assert.Null(ClipFileLocator.Resolve(clip, ProjectPath, _ => false));
    }

    // ───────── 全部を探す ─────────

    [Fact]
    public void 全部を探して場所を直す()
    {
        Assert.Throws<ArgumentNullException>(() => ClipFileLocator.LocateAll(null!, ProjectPath));
        string here = Touch("here.wav");
        string moved = Touch(Path.Combine("曲_素材", "moved.wav"));
        var ok = new AudioClipRegion(here, 0, 1);
        var relocate = new AudioClipRegion(@"D:\前のPC\moved.wav", 0, 1);
        var lost1 = new AudioClipRegion(@"D:\前のPC\lost.wav", 0, 1);
        var lost2 = new AudioClipRegion(@"d:\前のpc\LOST.wav", 480, 1);
        var other = new AudioClipRegion("/Users/me/other.wav", 0, 1);
        SequencerProject project = ProjectWith(ok, relocate, lost1, lost2, other);

        // MIDI トラックのクリップ（本来はない）は対象外
        project.Tracks[0].Clips.Add(new AudioClipRegion(@"D:\midi.wav", 0, 1));

        ClipLocateResult result = ClipFileLocator.LocateAll(project, ProjectPath);
        Assert.Equal(1, result.Relocated);
        Assert.Equal(here, ok.FilePath);
        Assert.Equal(moved, relocate.FilePath);

        // 大文字小文字だけ違う同じ場所は1件にまとめる。見つからないクリップは場所を変えない
        Assert.Equal(new[] { @"D:\前のPC\lost.wav", "/Users/me/other.wav" }, result.Missing);
        Assert.Equal(@"d:\前のpc\LOST.wav", lost2.FilePath);
        Assert.Equal(@"D:\midi.wav", project.Tracks[0].Clips[0].FilePath);
    }

    [Fact]
    public void 保存前に相対パスを求め直す()
    {
        Assert.Throws<ArgumentNullException>(() => ClipFileLocator.UpdateRelativePaths(null!, ProjectPath));
        Assert.Throws<ArgumentException>(() => ClipFileLocator.UpdateRelativePaths(SequencerProject.CreateDefault(), " "));
        Assert.Throws<ArgumentNullException>(() => ClipFileLocator.AudioClipsOf(null!));

        string existing = Touch(Path.Combine("曲_素材", "a.wav"));
        var found = new AudioClipRegion(existing, 0, 1) { RelativePath = "古い/a.wav" };
        var missing = new AudioClipRegion(_dir.File("ない.wav"), 0, 1) { RelativePath = "前/ない.wav" };
        var notQualified = new AudioClipRegion("相対/b.wav", 0, 1) { RelativePath = "前/b.wav" };
        SequencerProject project = ProjectWith(found, missing, notQualified);

        // 複数条件：絶対パス×ファイルがある
        //  (真,真)→求め直す (真,偽)→前のまま (偽,-)→前のまま
        ClipFileLocator.UpdateRelativePaths(project, ProjectPath);
        Assert.Equal("曲_素材/a.wav", found.RelativePath);
        Assert.Equal("前/ない.wav", missing.RelativePath);
        Assert.Equal("前/b.wav", notQualified.RelativePath);

        // ファイルがあるかの判定を差し替えられる
        ClipFileLocator.UpdateRelativePaths(project, ProjectPath, _ => true);
        Assert.Equal("ない.wav", missing.RelativePath);
        Assert.Equal("前/b.wav", notQualified.RelativePath);
    }

    [Fact]
    public void 複製は相対パスも写す()
    {
        var clip = new AudioClipRegion("a.wav", 1, 2, "名") { RelativePath = "x/a.wav" };
        Assert.Equal("x/a.wav", clip.Clone().RelativePath);
    }
}
