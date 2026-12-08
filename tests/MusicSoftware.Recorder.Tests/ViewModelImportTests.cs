using MusicSoftware.Core.Services;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>スマホなどから届いたファイルを録音一覧へ取り込むテスト。</summary>
public class ViewModelImportTests : ViewModelTestBase
{
    private string MakeInboxWav(string name)
    {
        string folder = Env.Temp.File("スマホから");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        TestAudio.WriteWav(path, new float[480], 48000, 1);
        return path;
    }

    [Fact]
    public void 取り込み_録音フォルダへ移して一覧で選ぶ_同じ名前は番号を付ける()
    {
        MakeWav("声.wav");
        string source = MakeInboxWav("声.WAV");
        using RecorderViewModel vm = Create();

        vm.ImportFiles(new[] { source });

        string moved = Path.Combine(Env.RecordingFolder, "声_2.wav");
        Assert.True(File.Exists(moved));
        Assert.False(File.Exists(source));
        Assert.Equal(moved, vm.SelectedRecording!.FilePath);
        Assert.Equal(2, vm.Recordings.Count);
        Assert.Equal("録音一覧に「声_2.wav」を加えました", Env.Status.Messages[^1]);
    }

    [Fact]
    public void 取り込み_録音フォルダがなければ作る_モードの窓口からも呼べる()
    {
        string source = MakeInboxWav("a.wav");
        using var module = new RecorderModule(Env.Context, Env.Platform);
        ((IAudioImportTarget)module).ImportAudioFiles(new[] { source });
        Assert.True(File.Exists(Path.Combine(Env.RecordingFolder, "a.wav")));
    }

    [Theory]
    [InlineData(true)] // IOException
    [InlineData(false)] // UnauthorizedAccessException
    public void 取り込み_移せない_元の場所に残してステータスで知らせる(bool io)
    {
        string source = MakeInboxWav("b.wav");
        Env.Files.MoveError = io ? new IOException("使用中") : new UnauthorizedAccessException("権限なし");
        using RecorderViewModel vm = Create();

        vm.ImportFiles(new[] { source });

        Assert.True(File.Exists(source));
        Assert.Equal("「b.wav」を録音フォルダへ移せませんでした。", Assert.Single(Env.Status.Messages));
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("WARN 取り込んだファイル"));
        Assert.Empty(vm.Recordings);
    }

    [Fact]
    public void 取り込み_空の一覧_何もしない()
    {
        using RecorderViewModel vm = Create();
        vm.ImportFiles(Array.Empty<string>());
        Assert.Empty(Env.Status.Messages);
        Assert.Throws<ArgumentNullException>(() => vm.ImportFiles(null!));
    }

    [Fact]
    public async Task 取り込み_録音中は一覧に加えるが選択は変えない()
    {
        MakeWav("old.wav");
        string source = MakeInboxWav("new.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "old.wav");
        vm.RecordCommand.Execute(null);

        vm.ImportFiles(new[] { source });

        Assert.Equal("old.wav", vm.SelectedRecording!.FileName);
        Assert.Contains(vm.Recordings, r => r.FileName == "new.wav");
        await vm.StopRecordingAsync();
    }

    [Fact]
    public void 取り込み_一覧で見つからなければ今の選択のまま()
    {
        // 移した後に一覧を取り直すと、MP3/WAV 以外（ここでは .m4a）は一覧に出ない
        MakeWav("keep.wav");
        string folder = Env.Temp.File("スマホから");
        Directory.CreateDirectory(folder);
        string source = Path.Combine(folder, "x.m4a");
        File.WriteAllText(source, "dummy");
        using RecorderViewModel vm = Create();
        vm.RefreshRecordingsCommand.Execute(null);
        Select(vm, "keep.wav");

        vm.ImportFiles(new[] { source });

        Assert.Equal("keep.wav", vm.SelectedRecording!.FileName);
    }
}
