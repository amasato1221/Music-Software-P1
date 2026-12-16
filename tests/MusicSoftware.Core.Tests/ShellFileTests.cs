using MusicSoftware.Core.Files;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// シェルのファイルメニュー（新規・開く・保存・名前を付けて保存・書き出し・最近使ったファイル）と Ctrl+N/O/S のテスト（U-SF-xx）。
/// 条件の組み合わせは docs/tests/ファイルメニュー_テスト仕様書.md の MCC 表。
/// </summary>
public class ShellFileTests
{
    private readonly FakeMode _plain = new("plain", 10);          // ファイル操作に対応していないモード
    private readonly FakeFileMode _seq = new("sequencer", 20);
    private readonly FakeFileMode _player = new("player", 30);
    private readonly MemorySettingsStore _store = new();
    private readonly HashSet<string> _existing = new(StringComparer.OrdinalIgnoreCase);

    public ShellFileTests()
    {
        foreach (FileCommand command in Enum.GetValues<FileCommand>())
        {
            _seq.Names[command] = "プロジェクト";
        }

        _player.Names[FileCommand.Open] = "曲を追加";
    }

    private static string P(string name) => Path.Combine(Path.GetTempPath(), name);

    private ShellViewModel Create(bool initialize = true)
    {
        var shell = new ShellViewModel(
            new IModeModule[] { _plain, _seq, _player }, _store, new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), "1.0.0")
        {
            FileExists = _existing.Contains,
        };
        if (initialize)
        {
            shell.Initialize();
        }

        return shell;
    }

    private static KeyInput Key(string key, bool down = true, bool repeat = false, bool shift = false) =>
        new(key, down, repeat, true, shift, false);

    private AppSettings Saved => (AppSettings)_store.Sections[ModeIds.App];

    [Fact]
    public void U_SF_01_初期化前はファイル操作の窓口なし()
    {
        ShellViewModel shell = Create(initialize: false);
        Assert.Null(shell.CurrentFileMode);                                 // タブ未選択（_selectedIndex < 0）
        Assert.False(shell.CanExecuteFile(FileCommand.New));
        Assert.Equal("新規(_N)", shell.FileCommandText(FileCommand.New));
    }

    [Fact]
    public void U_SF_02_対応していないモード_見出しは名前なし_押せない_キーはモードへ()
    {
        ShellViewModel shell = Create();
        Assert.Equal("plain", shell.SelectedMode.Id);
        Assert.Null(shell.CurrentFileMode);
        Assert.Equal("新規(_N)", shell.FileCommandText(FileCommand.New));
        Assert.Equal("開く(_O)…", shell.FileCommandText(FileCommand.Open));
        Assert.Equal("保存(_S)", shell.FileCommandText(FileCommand.Save));
        Assert.Equal("名前を付けて保存(_A)…", shell.FileCommandText(FileCommand.SaveAs));
        Assert.Equal("書き出し(_E)…", shell.FileCommandText(FileCommand.Export));
        foreach (FileCommand command in Enum.GetValues<FileCommand>())
        {
            Assert.False(shell.CanExecuteFile(command));
            Assert.False(shell.ExecuteFile(command));
        }

        Assert.False(shell.FileOpenCommand.CanExecute(null));
        Assert.False(shell.HandleKey(Key("O")));
        Assert.Contains("Key:O", _plain.Calls);
    }

    [Fact]
    public void U_SF_03_対応しているモード_見出しにモードの名前_メニューとコマンドで実行()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        Assert.Same(_seq, shell.CurrentFileMode);
        Assert.Equal("新規：プロジェクト(_N)", shell.FileCommandText(FileCommand.New));
        Assert.Equal("開く：プロジェクト(_O)…", shell.FileCommandText(FileCommand.Open));
        Assert.Equal("書き出し：プロジェクト(_E)…", shell.FileCommandText(FileCommand.Export));

        shell.FileNewCommand.Execute(null);
        shell.FileOpenCommand.Execute(null);
        shell.FileSaveCommand.Execute(null);
        shell.FileSaveAsCommand.Execute(null);
        shell.FileExportCommand.Execute(null);
        Assert.Equal(new[] { "File:New", "File:Open", "File:Save", "File:SaveAs", "File:Export" }, _seq.Calls.Where(c => c.StartsWith("File:", StringComparison.Ordinal)));
    }

    [Fact]
    public void U_SF_04_押せるかの判定_名前なし_一時的に押せない_押せる()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("player");
        Assert.False(shell.CanExecuteFile(FileCommand.New));    // モードあり・名前なし（T, F, -）
        Assert.True(shell.CanExecuteFile(FileCommand.Open));    // T, T, T
        _player.CanExecute = false;
        Assert.False(shell.CanExecuteFile(FileCommand.Open));   // T, T, F
        Assert.False(shell.ExecuteFile(FileCommand.Open));
        Assert.DoesNotContain("File:Open", _player.Calls);
    }

    [Fact]
    public void U_SF_05_モードを切り替えると押せるかが変わったことを知らせる()
    {
        ShellViewModel shell = Create();
        int changed = 0;
        shell.FileOpenCommand.CanExecuteChanged += (_, _) => changed++;
        shell.SwitchTo("player");
        Assert.Equal(1, changed);
        shell.RefreshFileCommands();
        Assert.Equal(2, changed);
    }

    [Theory]
    [InlineData("N", false, "File:New")]
    [InlineData("O", false, "File:Open")]
    [InlineData("S", false, "File:Save")]
    [InlineData("S", true, "File:SaveAs")]
    public void U_SF_06_CtrlNOSはモードより先に処理する(string key, bool shift, string expected)
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        _seq.KeyHandler = _ => true;   // 鍵盤などでモードが同じ文字キーを使っていても
        Assert.True(shell.HandleKey(Key(key, shift: shift)));
        Assert.Contains(expected, _seq.Calls);
        Assert.DoesNotContain("Key:" + key, _seq.Calls);
    }

    [Fact]
    public void U_SF_07_押しっぱなしの繰り返しは処理済みにするが画面は出さない_離したときはモードへ()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        Assert.True(shell.HandleKey(Key("S", repeat: true)));          // 押した・押せる・繰り返し
        Assert.DoesNotContain("File:Save", _seq.Calls);
        Assert.False(shell.HandleKey(Key("S", down: false)));         // 離した（F, -）→ モードへ
        Assert.Contains("Key:S", _seq.Calls);
    }

    [Fact]
    public void U_SF_08_モードが対応していない操作のキーはモードへ渡す()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("player");
        Assert.False(shell.HandleKey(Key("N")));                       // 押した・押せない（T, F）
        Assert.Contains("Key:N", _player.Calls);
        Assert.True(shell.HandleKey(Key("O")));
        Assert.Contains("File:Open", _player.Calls);
    }

    [Fact]
    public void U_SF_09_キーのない書き出しはコマンドから実行できる()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        Assert.True(shell.ExecuteShortcut("File.Export"));
        Assert.Contains("File:Export", _seq.Calls);
        shell.SwitchTo("plain");
        Assert.False(shell.ExecuteShortcut("File.Export"));
        Assert.False(shell.ExecuteAppCommand("File.Unknown"));
        Assert.Equal("Ctrl+O", shell.KeyTextOf("File.Open"));
        Assert.Equal("Ctrl+Shift+S", shell.KeyTextOf("File.SaveAs"));
        Assert.Equal(string.Empty, shell.KeyTextOf("File.Export"));
        Assert.Null(shell.ShortcutCatalog.Find("Player.AddFiles"));
        Assert.Null(shell.ShortcutCatalog.Find("Player.SavePlaylist"));
        Assert.Null(shell.ShortcutCatalog.Find("Sequencer.Save"));
    }

    [Fact]
    public void U_SF_10_モードが使ったファイルを記録して保存する_空のパスは無視()
    {
        ShellViewModel shell = Create();
        _seq.RaiseFileUsed(P("a.msproj"));
        _player.RaiseFileUsed(P("b.wav"));
        _player.RaiseFileUsed(string.Empty);
        Assert.Equal(new[] { P("b.wav"), P("a.msproj") }, shell.RecentFiles.Select(f => f.Path));
        Assert.Equal(new[] { "player", "sequencer" }, shell.RecentFiles.Select(f => f.ModeId));
        Assert.Equal(2, Saved.RecentFiles!.Count);
        Assert.True(shell.ClearRecentFilesCommand.CanExecute(null));
    }

    [Fact]
    public void U_SF_11_起動時に保存した一覧を読む_見出しはモードの表示名()
    {
        _store.Sections[ModeIds.App] = new AppSettings
        {
            RecentFiles = new()
            {
                new RecentFileEntry { Path = P("a.msproj"), ModeId = "sequencer" },
                new RecentFileEntry { Path = P("old.kit"), ModeId = "removed" },
            },
        };
        ShellViewModel shell = Create();
        Assert.Equal(2, shell.RecentFiles.Count);
        Assert.Equal("_1 a.msproj（名前sequencer）", shell.RecentFileHeader(0));
        Assert.Equal("_2 old.kit（removed）", shell.RecentFileHeader(1));   // モードがなければIDのまま
    }

    [Fact]
    public void U_SF_12_最近使ったファイルを開く_モードへ切り替えて開く()
    {
        ShellViewModel shell = Create();
        _existing.Add(P("a.msproj"));
        _seq.RaiseFileUsed(P("a.msproj"));
        Assert.True(shell.OpenRecentFile(shell.RecentFiles[0]));
        Assert.Equal("sequencer", shell.CurrentModeId);
        Assert.Contains("Recent:" + P("a.msproj"), _seq.Calls);

        _seq.OpenResult = false;                                        // モードが開けなかった（取り消し・読めない）
        Assert.False(shell.OpenRecentFile(shell.RecentFiles[0]));
        Assert.Single(shell.RecentFiles);                               // 一覧には残す
        Assert.Throws<ArgumentNullException>(() => shell.OpenRecentFile(null!));
    }

    [Fact]
    public void U_SF_13_最近使ったファイルを開く_ファイルがなければ知らせて外す()
    {
        ShellViewModel shell = Create();
        _seq.RaiseFileUsed(P("gone.msproj"));
        Assert.False(shell.OpenRecentFile(shell.RecentFiles[0]));
        Assert.Empty(shell.RecentFiles);
        Assert.Empty(Saved.RecentFiles!);
        Assert.Equal("ファイルが見つからないため、一覧から外しました：gone.msproj", shell.StatusMessage);
        Assert.Equal("plain", shell.CurrentModeId);                    // 切り替えない
        Assert.DoesNotContain(_seq.Calls, c => c.StartsWith("Recent:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("plain")]     // あるが対応していないモード
    [InlineData("removed")]   // ないモード
    public void U_SF_14_最近使ったファイルを開く_開けるモードがなければ知らせて外す(string modeId)
    {
        _store.Sections[ModeIds.App] = new AppSettings { RecentFiles = new() { new RecentFileEntry { Path = P("x.dat"), ModeId = modeId } } };
        ShellViewModel shell = Create();
        _existing.Add(P("x.dat"));
        Assert.False(shell.OpenRecentFile(shell.RecentFiles[0]));
        Assert.Empty(shell.RecentFiles);
        Assert.Equal("開けるモードがないため、一覧から外しました：x.dat", shell.StatusMessage);
    }

    [Fact]
    public void U_SF_15_一覧を消去()
    {
        ShellViewModel shell = Create();
        Assert.False(shell.ClearRecentFilesCommand.CanExecute(null));
        _seq.RaiseFileUsed(P("a.msproj"));
        shell.ClearRecentFilesCommand.Execute(null);
        Assert.Empty(shell.RecentFiles);
        Assert.Empty(Saved.RecentFiles!);
        Assert.False(shell.ClearRecentFilesCommand.CanExecute(null));
        Assert.Equal("最近使ったファイルの一覧を消去しました", shell.StatusMessage);
    }
}
