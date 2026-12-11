using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests.AudioTracks;

/// <summary>「素材をまとめて保存」のコピー処理（Issue #109、詳細設計 6.10.1）のテスト。</summary>
public sealed class ClipAssetCollectorTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string ProjectPath => _dir.File("曲.msproj");

    private string Assets => Path.Combine(_dir.Path, "曲_素材");

    private string Touch(string relative, string content = "x")
    {
        string path = Path.Combine(_dir.Path, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static SequencerProject ProjectWith(params AudioClipRegion[] clips)
    {
        var project = SequencerProject.CreateDefault();
        var audio = new SequencerTrack { Name = "音声", Kind = TrackKind.Audio };
        audio.Clips.AddRange(clips);
        project.Tracks.Add(audio);
        return project;
    }

    [Fact]
    public void 引数()
    {
        Assert.Throws<ArgumentNullException>(() => ClipAssetCollector.Collect(null!, ProjectPath));
        Assert.Throws<ArgumentException>(() => ClipAssetCollector.Collect(SequencerProject.CreateDefault(), " "));
    }

    [Fact]
    public void 音声クリップがなければ何もしない()
    {
        ClipCollectResult result = ClipAssetCollector.Collect(SequencerProject.CreateDefault(), ProjectPath);
        Assert.Equal(Assets, result.Folder);
        Assert.Equal(0, result.Copied);
        Assert.Equal(0, result.AlreadyInside);
        Assert.Empty(result.Failed);
        Assert.False(Directory.Exists(Assets));
    }

    [Fact]
    public void コピーして場所を直す_同じファイルは1回_同じ名前は番号()
    {
        string a = Touch(Path.Combine("元1", "kick.wav"), "1");
        string b = Touch(Path.Combine("元2", "kick.wav"), "2");
        string inside = Touch(Path.Combine("曲_素材", "snare.wav"));
        var clipA1 = new AudioClipRegion(a, 0, 1);
        var clipA2 = new AudioClipRegion(a.ToUpperInvariant(), 480, 1); // 大文字小文字だけ違う同じファイル
        var clipB = new AudioClipRegion(b, 960, 1);
        var clipInside = new AudioClipRegion(inside, 0, 1);
        var lost = new AudioClipRegion(_dir.File("ない.wav"), 0, 1);
        SequencerProject project = ProjectWith(clipA1, clipA2, clipB, clipInside, lost);

        ClipCollectResult result = ClipAssetCollector.Collect(project, ProjectPath);

        Assert.Equal(2, result.Copied);
        Assert.Equal(1, result.AlreadyInside);
        Assert.Equal(new[] { "ない.wav" }, result.Failed);
        Assert.Equal(Path.Combine(Assets, "kick.wav"), clipA1.FilePath);
        Assert.Equal(clipA1.FilePath, clipA2.FilePath);
        Assert.Equal(Path.Combine(Assets, "kick (2).wav"), clipB.FilePath);
        Assert.Equal("2", File.ReadAllText(clipB.FilePath));
        Assert.Equal(inside, clipInside.FilePath);
        Assert.Equal(_dir.File("ない.wav"), lost.FilePath);

        // 元のファイルは消さない
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(b));
    }

    [Fact]
    public void 番号は空いているところまで進める()
    {
        Directory.CreateDirectory(Assets);
        Assert.Equal(Path.Combine(Assets, "a.wav"), ClipAssetCollector.UniquePath(Assets, "a.wav"));
        Touch(Path.Combine("曲_素材", "a.wav"));
        Touch(Path.Combine("曲_素材", "a (2).wav"));
        Assert.Equal(Path.Combine(Assets, "a (3).wav"), ClipAssetCollector.UniquePath(Assets, "a.wav"));
        Touch(Path.Combine("曲_素材", "noext"));
        Assert.Equal(Path.Combine(Assets, "noext (2)"), ClipAssetCollector.UniquePath(Assets, "noext"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void コピーできなければ元の場所のまま(bool ioError)
    {
        string a = Touch(Path.Combine("元", "a.wav"));
        var clip = new AudioClipRegion(a, 0, 1);
        SequencerProject project = ProjectWith(clip);
        ClipCollectResult result = ClipAssetCollector.Collect(project, ProjectPath, (_, _) =>
        {
            if (ioError)
            {
                throw new IOException("ディスクがいっぱい");
            }

            throw new UnauthorizedAccessException("書けない");
        });
        Assert.Equal(0, result.Copied);
        Assert.Equal(new[] { "a.wav" }, result.Failed);
        Assert.Equal(a, clip.FilePath);
    }

    [Fact]
    public void 予期しない例外はそのまま投げる()
    {
        string a = Touch(Path.Combine("元", "a.wav"));
        SequencerProject project = ProjectWith(new AudioClipRegion(a, 0, 1));
        Assert.Throws<InvalidOperationException>(() => ClipAssetCollector.Collect(project, ProjectPath, (_, _) => throw new InvalidOperationException()));
    }
}
