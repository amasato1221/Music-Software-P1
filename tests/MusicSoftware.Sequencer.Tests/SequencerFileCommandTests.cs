using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// シーケンサーのファイルメニュー対応（新規・開く・保存・名前を付けて保存・書き出し・最近使ったファイル）のテスト（U-QF-xx）。
/// 条件の組み合わせは docs/tests/ファイルメニュー_テスト仕様書.md の MCC 表。
/// </summary>
public sealed class SequencerFileCommandTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private readonly List<string> _used = new();
    private readonly SequencerModule _module;

    public SequencerFileCommandTests()
    {
        _module = new SequencerModule(_env.CreateContext());
        _module.FileUsed += (_, path) => _used.Add(path);
    }

    public void Dispose()
    {
        _module.Dispose();
        _dir.Dispose();
    }

    private void AddNote() =>
        _module.Sequencer.Document.History.Execute(new AddNotesCommand(_module.Sequencer.Document.SelectedTrack!, new[] { new NoteEvent(0, 480, 60, 100) }));

    [Fact]
    public void U_QF_01_すべての操作に対応_見出しの名前()
    {
        IFileCommandMode files = _module;
        Assert.Equal("プロジェクト", files.FileCommandName(FileCommand.New));
        Assert.Equal("プロジェクト", files.FileCommandName(FileCommand.Open));
        Assert.Equal("プロジェクト", files.FileCommandName(FileCommand.Save));
        Assert.Equal("プロジェクト", files.FileCommandName(FileCommand.SaveAs));
        Assert.Equal("音声ファイル", files.FileCommandName(FileCommand.Export));
        Assert.True(files.CanExecuteFileCommand(FileCommand.Save));        // 書き出し以外（F, -）
        Assert.True(files.CanExecuteFileCommand(FileCommand.Export));      // 書き出し・書き出し中でない（T, T）
    }

    [Fact]
    public async Task U_QF_02_書き出し中は書き出しだけ押せない()
    {
        bool? exportDuring = null;
        bool? saveDuring = null;
        _module.Sequencer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(_module.Sequencer.IsExporting) && _module.Sequencer.IsExporting)
            {
                exportDuring = _module.CanExecuteFileCommand(FileCommand.Export);   // 書き出し・書き出し中（T, F）
                saveDuring = _module.CanExecuteFileCommand(FileCommand.Save);
            }
        };
        _env.Dialogs.SaveResults.Enqueue(_dir.File("out.wav"));
        _module.Sequencer.ExportDialogHandler = _ => true;
        Assert.True(await _module.Sequencer.ExportAudioAsync());
        Assert.False(exportDuring);
        Assert.True(saveDuring);
    }

    [Fact]
    public void U_QF_03_名前を付けて保存_保存_開く_新規を実行し_開いた保存したファイルを記録する()
    {
        string path = _dir.File("曲.msproj");
        AddNote();
        _env.Dialogs.SaveResults.Enqueue(path);
        _module.ExecuteFileCommand(FileCommand.SaveAs);
        Assert.Equal(path, _module.Sequencer.Document.FilePath);
        _module.ExecuteFileCommand(FileCommand.Save);                     // 2 回目は上書き
        Assert.Equal(new[] { path, path }, _used);

        _module.ExecuteFileCommand(FileCommand.New);
        Assert.Null(_module.Sequencer.Document.FilePath);

        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        _module.ExecuteFileCommand(FileCommand.Open);
        Assert.Equal(path, _module.Sequencer.Document.FilePath);
        Assert.Single(_module.Sequencer.Document.SelectedTrack!.Notes);
        Assert.Equal(3, _used.Count);
    }

    [Fact]
    public void U_QF_04_書き出しは書き出しの画面を開く()
    {
        int shown = 0;
        _module.Sequencer.ExportDialogHandler = _ => { shown++; return false; };
        _module.ExecuteFileCommand(FileCommand.Export);
        Assert.Equal(1, shown);
        Assert.Empty(_used);
    }

    [Fact]
    public void U_QF_05_保存できない_開けないときは記録しない()
    {
        _env.Dialogs.SaveResults.Enqueue(Path.Combine(_dir.Path, "ない", "a.msproj"));
        _module.ExecuteFileCommand(FileCommand.SaveAs);
        string broken = _dir.File("broken.msproj");
        File.WriteAllText(broken, "{ 壊れている");
        Assert.False(_module.OpenRecentFile(broken));
        Assert.Empty(_used);
    }

    [Fact]
    public void U_QF_06_最近使ったファイル_確認でいいえなら開かない_はいなら開く()
    {
        string path = _dir.File("a.msproj");
        _env.Dialogs.SaveResults.Enqueue(path);
        _module.Sequencer.SaveAs();
        _used.Clear();

        AddNote();                                                        // 保存していない変更あり
        _env.Dialogs.ConfirmResults.Enqueue(false);
        Assert.False(_module.OpenRecentFile(path));                       // 確認 F → 読まない
        Assert.Empty(_used);

        _env.Dialogs.ConfirmResults.Enqueue(true);
        Assert.True(_module.OpenRecentFile(path));                        // 確認 T・読める T
        Assert.Empty(_module.Sequencer.Document.SelectedTrack!.Notes);
        Assert.Equal(new[] { path }, _used);
        Assert.Throws<ArgumentException>(() => _module.OpenRecentFile(string.Empty));
    }

    [Fact]
    public void U_QF_07_受け取り先がなくても保存できる()
    {
        using var module = new SequencerModule(_env.CreateContext());
        _env.Dialogs.SaveResults.Enqueue(_dir.File("b.msproj"));
        module.ExecuteFileCommand(FileCommand.SaveAs);
        Assert.Equal(_dir.File("b.msproj"), module.Sequencer.Document.FilePath);
    }
}
