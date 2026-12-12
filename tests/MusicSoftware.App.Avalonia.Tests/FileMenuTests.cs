using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>Mac 版のファイルメニュー（見出し・押せるか・キー表記・最近使ったファイル）のテスト（U-FM-xx）。</summary>
public class FileMenuTests
{
    [Fact]
    public void U_FM_01_モードに合わせて見出しと押せるかが変わる_キー表記() => Ui.Run(() =>
    {
        var files = new FileModule("files", 1);
        using var f = new ShellFixture(ShellFixture.With(files, new PlainModule("plain", 2)));
        MainWindow w = f.Window;
        w.FileMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
        Assert.Equal("開く：曲(_O)…", w.FileMenuItems[FileCommand.Open].Header);
        Assert.Equal("新規(_N)", w.FileMenuItems[FileCommand.New].Header);
        Assert.True(w.FileMenuItems[FileCommand.Open].Command!.CanExecute(null));
        Assert.False(w.FileMenuItems[FileCommand.New].Command!.CanExecute(null));
        Assert.NotNull(w.FileMenuItems[FileCommand.Open].InputGesture);
        Assert.Null(w.FileMenuItems[FileCommand.Export].InputGesture);

        w.FileMenuItems[FileCommand.Open].Command!.Execute(null);
        Assert.Equal(1, files.OpenCount);

        f.Shell.SwitchTo("plain");
        w.FileMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
        Assert.Equal("開く(_O)…", w.FileMenuItems[FileCommand.Open].Header);
        Assert.False(w.FileMenuItems[FileCommand.Open].Command!.CanExecute(null));
    });

    [Fact]
    public void U_FM_02_最近使ったファイル_開くと消去() => Ui.Run(() =>
    {
        string path = Path.Combine(Path.GetTempPath(), $"recent_{Guid.NewGuid():N}.wav");
        File.WriteAllText(path, string.Empty);
        try
        {
            var files = new FileModule("files", 1);
            using var f = new ShellFixture(ShellFixture.With(new PlainModule("plain", 0), files));
            MainWindow w = f.Window;
            w.FileMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
            Assert.False(w.RecentFilesMenu.IsEnabled);                      // 空

            files.Use(path);
            w.RecentFilesMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));   // 子メニュー自身では作り直さない
            Assert.Single(w.RecentFilesMenu.Items);
            w.FileMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
            Assert.True(w.RecentFilesMenu.IsEnabled);
            Assert.Equal(3, w.RecentFilesMenu.Items.Count);                 // ファイル・区切り・一覧を消去
            var item = (MenuItem)w.RecentFilesMenu.Items[0]!;
            Assert.Equal($"_1 {Path.GetFileName(path).Replace("_", "__", StringComparison.Ordinal)}（files）", item.Header);
            Assert.Equal(path, ToolTip.GetTip(item));

            f.Shell.SwitchTo("plain");
            ShellFixture.Press(item);
            Assert.Equal("files", f.Shell.CurrentModeId);
            Assert.Equal(new[] { path }, files.Opened);

            ShellFixture.Press((MenuItem)w.RecentFilesMenu.Items[2]!);
            Assert.Empty(f.Shell.RecentFiles);
        }
        finally
        {
            File.Delete(path);
        }
    });

    /// <summary>「開く」だけに対応したモード</summary>
    private sealed class FileModule(string id, int order) : PlainModule(id, order), IFileCommandMode
    {
        public event EventHandler<string>? FileUsed;

        public int OpenCount { get; private set; }

        public List<string> Opened { get; } = new();

        public string? FileCommandName(FileCommand command) => command == FileCommand.Open ? "曲" : null;

        public bool CanExecuteFileCommand(FileCommand command) => true;

        public void ExecuteFileCommand(FileCommand command) => OpenCount++;

        public bool OpenRecentFile(string path)
        {
            Opened.Add(path);
            return true;
        }

        public void Use(string path) => FileUsed?.Invoke(this, path);
    }
}
