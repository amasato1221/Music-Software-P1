using MusicSoftware.Core.Modes;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>
/// プレイヤーのファイルメニュー対応（開く＝曲を追加、保存＝プレイリスト、最近使ったファイル）のテスト（U-PF-xx）。
/// 条件の組み合わせは docs/tests/ファイルメニュー_テスト仕様書.md の MCC 表。
/// </summary>
public class PlayerFileCommandTests
{
    private readonly PlayerFixture _f = new();
    private readonly List<string> _used = new();

    private PlayerModeModule CreateModule()
    {
        var module = (PlayerModeModule)PlayerMode.Create(_f.Context, _f.Deps);
        module.FileUsed += (_, path) => _used.Add(path);
        return module;
    }

    [Fact]
    public void U_PF_01_対応する操作は開くと保存だけ_いつでも押せる()
    {
        IFileCommandMode module = CreateModule();
        Assert.Null(module.FileCommandName(FileCommand.New));
        Assert.Equal("曲を追加", module.FileCommandName(FileCommand.Open));
        Assert.Equal("プレイリスト", module.FileCommandName(FileCommand.Save));
        Assert.Null(module.FileCommandName(FileCommand.SaveAs));
        Assert.Null(module.FileCommandName(FileCommand.Export));
        Assert.True(module.CanExecuteFileCommand(FileCommand.Open));
    }

    [Fact]
    public void U_PF_02_開く_1曲なら記録する()
    {
        PlayerModeModule module = CreateModule();
        _f.Dialogs.OpenResults.Enqueue([TestPaths.Song(0)]);
        module.ExecuteFileCommand(FileCommand.Open);
        Assert.Single(((PlayerViewModel)module.ViewModel).Tracks);
        Assert.Equal(SupportedFormats.AudioFilter, _f.Dialogs.OpenFilters[0]);
        Assert.Equal(new[] { TestPaths.Song(0) }, _used);
    }

    [Fact]
    public void U_PF_03_開く_取り消し_複数曲_対応していない形式だけなら記録しない()
    {
        PlayerModeModule module = CreateModule();
        module.ExecuteFileCommand(FileCommand.Open);                          // 取り消し（0 件）
        _f.Dialogs.OpenResults.Enqueue([TestPaths.Song(0), TestPaths.Song(1)]);
        module.ExecuteFileCommand(FileCommand.Open);                          // 2 曲（追加あり・1件でない）
        Assert.Equal(2, ((PlayerViewModel)module.ViewModel).Tracks.Count);
        _f.Dialogs.OpenResults.Enqueue([Path.Combine(TestPaths.Root, "x.txt")]);
        module.ExecuteFileCommand(FileCommand.Open);                          // 1 件だが追加 0（形式違い）
        Assert.Empty(_used);
    }

    [Fact]
    public void U_PF_04_保存_プレイリストを保存して記録する()
    {
        PlayerModeModule module = CreateModule();
        module.Enqueue([TestPaths.Song(0)], playNow: false);
        _f.Dialogs.SaveResult = Path.Combine(TestPaths.Root, "s.m3u8");
        module.ExecuteFileCommand(FileCommand.Save);
        Assert.True(_f.Files.Exists(_f.Dialogs.SaveResult));
        Assert.Equal(new[] { _f.Dialogs.SaveResult }, _used);
    }

    [Fact]
    public void U_PF_05_プレイリストを開く_ボタンからも記録する_取り消しは記録しない()
    {
        PlayerModeModule module = CreateModule();
        var vm = (PlayerViewModel)module.ViewModel;
        string list = Path.Combine(TestPaths.Root, "l.m3u");
        _f.Files.Files[list] = "x.mp3\n";
        vm.OpenPlaylistCommand.Execute(null);                                 // 取り消し
        _f.Dialogs.OpenResults.Enqueue([list]);
        vm.OpenPlaylistCommand.Execute(null);
        Assert.Equal(new[] { list }, _used);
    }

    [Fact]
    public void U_PF_06_最近使ったファイル_曲は足してすぐ再生()
    {
        PlayerModeModule module = CreateModule();
        var vm = (PlayerViewModel)module.ViewModel;
        Assert.True(module.OpenRecentFile(TestPaths.Song(1)));
        Assert.Single(vm.Tracks);
        Assert.Equal(PlaybackState.Playing, vm.State);
        Assert.Equal(new[] { TestPaths.Song(1) }, _used);
        Assert.Throws<ArgumentException>(() => module.OpenRecentFile(string.Empty));
    }

    [Fact]
    public void U_PF_07_最近使ったファイル_プレイリストは置き換える()
    {
        PlayerModeModule module = CreateModule();
        var vm = (PlayerViewModel)module.ViewModel;
        module.Enqueue([TestPaths.Song(0)], playNow: false);
        string list = Path.Combine(TestPaths.Root, "l.m3u");
        _f.Files.Files[list] = "x.mp3\ny.mp3\n";
        Assert.True(module.OpenRecentFile(list));
        Assert.Equal(["x", "y"], vm.Tracks.Select(t => t.Title));
        Assert.Equal(new[] { list }, _used);
    }

    [Fact]
    public void U_PF_08_最近使ったファイル_読めないプレイリスト_形式違いは開けない()
    {
        PlayerModeModule module = CreateModule();
        _f.Files.Throw = new IOException("だめ");
        Assert.False(module.OpenRecentFile(Path.Combine(TestPaths.Root, "l.m3u")));
        Assert.Single(_f.Dialogs.Errors);
        Assert.False(module.OpenRecentFile(Path.Combine(TestPaths.Root, "x.txt")));
        Assert.Empty(_used);
    }

    [Fact]
    public void U_PF_09_受け取り先がなくても動く()
    {
        // ViewModel 単体（モジュールなし）とモジュール（画面なし）で、記録の受け取り先がないとき
        PlayerViewModel vm = _f.CreateViewModel();
        _f.Dialogs.OpenResults.Enqueue([TestPaths.Song(0)]);
        vm.AddFilesFromDialog();
        Assert.True(vm.OpenRecentFile(TestPaths.Song(1)));
        Assert.Equal(2, vm.Tracks.Count);

        var module = (PlayerModeModule)PlayerMode.Create(_f.Context, _f.Deps);
        Assert.True(module.OpenRecentFile(TestPaths.Song(2)));
    }
}
