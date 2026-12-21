using MusicSoftware.Core.FileOpen;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>
/// 起動引数「--mode recorder」で渡されたファイル（DJ1 で録ったミックスなど）を録音フォルダへ写して開くテスト（DJ1 の L-04）。
/// </summary>
public class ViewModelOpenCopyTests : ViewModelTestBase
{
    private string MakeOutsideWav(string name)
    {
        string folder = Env.Temp.File("DJ1の録音");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        TestAudio.WriteWav(path, new float[480], 48000, 1);
        return path;
    }

    [Fact]
    public async Task 録音フォルダへ写して選ぶ_元のファイルは残す_同じ名前は番号を付ける()
    {
        MakeWav("ミックス.wav");
        string source = MakeOutsideWav("ミックス.WAV");
        using RecorderViewModel vm = Create();

        Assert.Equal(1, await vm.OpenCopiesAsync([source]));

        string copied = Path.Combine(Env.RecordingFolder, "ミックス_2.wav");
        Assert.True(File.Exists(copied));
        Assert.True(File.Exists(source));
        Assert.Equal(copied, vm.SelectedRecording!.FilePath);
        Assert.Equal(2, vm.Recordings.Count);
        Assert.Equal("「ミックス.WAV」を録音フォルダへ写しています…", Env.Status.Messages[0]);
        Assert.Equal("録音一覧に「ミックス_2.wav」を開きました", Env.Status.Messages[^1]);
        Assert.Empty(Env.Tasks.Running);
    }

    [Fact]
    public async Task 録音フォルダがなければ作る_複数なら件数を添える()
    {
        string a = MakeOutsideWav("a.wav");
        string b = MakeOutsideWav("b.wav");
        using RecorderViewModel vm = Create();

        Assert.Equal(2, await vm.OpenCopiesAsync([a, b]));

        Assert.True(File.Exists(Path.Combine(Env.RecordingFolder, "a.wav")));
        Assert.Equal("b.wav", vm.SelectedRecording!.FileName);
        Assert.Equal("録音一覧に「b.wav」ほか 1 件を開きました", Env.Status.Messages[^1]);
    }

    [Fact]
    public async Task すでに録音フォルダにあるファイルは写さずに選ぶ()
    {
        string inside = MakeWav("録音_1.wav");
        MakeWav("録音_2.wav");
        using RecorderViewModel vm = Create();

        Assert.Equal(1, await vm.OpenCopiesAsync([inside]));

        Assert.Equal(2, vm.Recordings.Count);
        Assert.Equal(inside, vm.SelectedRecording!.FilePath);
        Assert.Equal("録音一覧に「録音_1.wav」を開きました", Assert.Single(Env.Status.Messages));
    }

    [Theory]
    [InlineData(true)] // IOException
    [InlineData(false)] // UnauthorizedAccessException
    public async Task 写せない_ステータスで知らせて一覧は変えない(bool io)
    {
        string source = MakeOutsideWav("b.wav");
        Env.Files.CopyError = io ? new IOException("使用中") : new UnauthorizedAccessException("権限なし");
        using RecorderViewModel vm = Create();

        Assert.Equal(0, await vm.OpenCopiesAsync([source]));

        Assert.True(File.Exists(source));
        Assert.Equal("「b.wav」を録音フォルダへ写せませんでした。", Env.Status.Messages[^1]);
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("WARN 渡されたファイル"));
        Assert.Empty(vm.Recordings);
        Assert.Empty(Env.Tasks.Running);
    }

    [Fact]
    public async Task 空の一覧_何もしない()
    {
        using RecorderViewModel vm = Create();
        Assert.Equal(0, await vm.OpenCopiesAsync([]));
        Assert.Empty(Env.Status.Messages);
        await Assert.ThrowsAsync<ArgumentNullException>(() => vm.OpenCopiesAsync(null!));
    }

    [Fact]
    public async Task 録音中は一覧に加えるが選択は変えない()
    {
        MakeWav("old.wav");
        string source = MakeOutsideWav("new.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "old.wav");
        vm.RecordCommand.Execute(null);

        await vm.OpenCopiesAsync([source]);

        Assert.Equal("old.wav", vm.SelectedRecording!.FileName);
        Assert.Contains(vm.Recordings, r => r.FileName == "new.wav");
        await vm.StopRecordingAsync();
    }

    [Fact]
    public async Task 写したファイルが一覧に出なければ今の選択のまま()
    {
        // 一覧に出るのは WAV・MP3 だけなので、ほかの種類を写しても選択は変わらない
        MakeWav("keep.wav");
        string folder = Env.Temp.File("DJ1の録音");
        Directory.CreateDirectory(folder);
        string source = Path.Combine(folder, "x.m4a");
        File.WriteAllText(source, "dummy");
        using RecorderViewModel vm = Create();
        vm.RefreshRecordingsCommand.Execute(null);
        Select(vm, "keep.wav");

        await vm.OpenCopiesAsync([source]);

        Assert.Equal("keep.wav", vm.SelectedRecording!.FileName);
    }

    [Theory]
    [InlineData("a.wav", true)]
    [InlineData("sub/a.wav", false)]
    [InlineData("../a.wav", false)]
    public void IsInFolder_直下だけ(string relative, bool expected)
    {
        string folder = Env.RecordingFolder;
        Assert.Equal(expected, RecorderViewModel.IsInFolder(Path.Combine(folder, relative), folder));
        Assert.Equal(expected, RecorderViewModel.IsInFolder(Path.Combine(folder, relative), folder + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void IsInFolder_ドライブ直下などフォルダのないパスは_false()
    {
        Assert.False(RecorderViewModel.IsInFolder(Path.GetPathRoot(Path.GetTempPath())!, Env.RecordingFolder));
    }

    // ───────────── モードの窓口（IRequestedFileOpenTarget） ─────────────

    [Theory]
    [InlineData("mix.wav", true)]
    [InlineData("MIX.MP3", true)]
    [InlineData("mix.flac", false)]
    [InlineData("list.m3u8", false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    public void 窓口_WAV_MP3_だけを受け付ける_モードの指定のときだけの開き先(string path, bool expected)
    {
        using var module = new RecorderModule(Env.Context, Env.Platform);
        IFileOpenTarget target = module;
        Assert.IsAssignableFrom<IRequestedFileOpenTarget>(module);
        Assert.Equal(ModeIds.Recorder, target.ModeId);
        Assert.Equal(expected, target.CanOpenFile(path));
    }

    [Fact]
    public async Task 窓口_写して開く_空なら開けない()
    {
        string source = MakeOutsideWav("mix.wav");
        using var module = new RecorderModule(Env.Context, Env.Platform);
        IFileOpenTarget target = module;

        Assert.True(target.OpenFiles([source]));
        string copied = Path.Combine(Env.RecordingFolder, "mix.wav");
        for (int i = 0; i < 100 && !Env.Status.Messages.Contains("録音一覧に「mix.wav」を開きました"); i++)
        {
            await Task.Delay(20);
        }

        Assert.True(File.Exists(copied));
        Assert.False(target.OpenFiles([]));
        Assert.Throws<ArgumentNullException>(() => target.OpenFiles(null!));
    }
}
