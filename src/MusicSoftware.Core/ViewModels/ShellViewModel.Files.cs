using MusicSoftware.Core.Files;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;

namespace MusicSoftware.Core.ViewModels;

/// <summary>
/// 「ファイル」メニュー（新規・開く・保存・名前を付けて保存・書き出し・最近使ったファイル）と Ctrl+N/O/S。
/// 操作は表示中のモード（<see cref="IFileCommandMode"/>）へ渡し、対応していないモードでは押せない。
/// </summary>
public sealed partial class ShellViewModel
{
    private RecentFileList _recentFiles = new();

    /// <summary>新規（Ctrl+N）</summary>
    public RelayCommand FileNewCommand { get; private set; } = null!;

    /// <summary>開く（Ctrl+O）</summary>
    public RelayCommand FileOpenCommand { get; private set; } = null!;

    /// <summary>保存（Ctrl+S）</summary>
    public RelayCommand FileSaveCommand { get; private set; } = null!;

    /// <summary>名前を付けて保存（Ctrl+Shift+S）</summary>
    public RelayCommand FileSaveAsCommand { get; private set; } = null!;

    /// <summary>書き出し</summary>
    public RelayCommand FileExportCommand { get; private set; } = null!;

    /// <summary>最近使ったファイルの一覧を空にする</summary>
    public RelayCommand ClearRecentFilesCommand { get; private set; } = null!;

    /// <summary>最近使ったファイル（新しい順）</summary>
    public IReadOnlyList<RecentFile> RecentFiles => _recentFiles.Items;

    /// <summary>表示中のモードのファイル操作の窓口（対応していなければ null）</summary>
    public IFileCommandMode? CurrentFileMode => _selectedIndex >= 0 ? SelectedMode as IFileCommandMode : null;

    /// <summary>ファイルがあるか（試験で差し替える）</summary>
    internal Func<string, bool> FileExists { get; set; } = File.Exists;

    /// <summary>メニューの見出し（例：「開く：曲を追加(_O)…」）。対応していなければ名前を添えない。</summary>
    public string FileCommandText(FileCommand command)
    {
        (string label, string access, bool dialog) = command switch
        {
            FileCommand.New => ("新規", "N", false),
            FileCommand.Open => ("開く", "O", true),
            FileCommand.Save => ("保存", "S", false),
            FileCommand.SaveAs => ("名前を付けて保存", "A", true),
            _ => ("書き出し", "E", true),
        };
        string? name = CurrentFileMode?.FileCommandName(command);
        string detail = name is null ? string.Empty : $"：{name}";
        return $"{label}{detail}(_{access}){(dialog ? "…" : string.Empty)}";
    }

    /// <summary>表示中のモードでその操作ができるか。</summary>
    public bool CanExecuteFile(FileCommand command) =>
        CurrentFileMode is { } mode && mode.FileCommandName(command) is not null && mode.CanExecuteFileCommand(command);

    /// <summary>表示中のモードでその操作を行う。できなければ false。</summary>
    public bool ExecuteFile(FileCommand command)
    {
        if (!CanExecuteFile(command))
        {
            return false;
        }

        CurrentFileMode!.ExecuteFileCommand(command);
        return true;
    }

    /// <summary>メニューを開くときやモードを切り替えたときに、押せるかどうかを更新する。</summary>
    public void RefreshFileCommands()
    {
        FileNewCommand.RaiseCanExecuteChanged();
        FileOpenCommand.RaiseCanExecuteChanged();
        FileSaveCommand.RaiseCanExecuteChanged();
        FileSaveAsCommand.RaiseCanExecuteChanged();
        FileExportCommand.RaiseCanExecuteChanged();
        ClearRecentFilesCommand.RaiseCanExecuteChanged();
    }

    /// <summary>最近使ったファイルのメニューの見出し。</summary>
    public string RecentFileHeader(int index)
    {
        RecentFile file = _recentFiles.Items[index];
        string modeName = Modes.FirstOrDefault(m => m.Id == file.ModeId)?.DisplayName ?? file.ModeId;
        return RecentFileList.MenuHeader(index, file, modeName);
    }

    /// <summary>
    /// 最近使ったファイルを開く。そのモードへ切り替えてから開く。
    /// ファイルがない・開けるモードがないときは知らせて一覧から外す。
    /// </summary>
    /// <returns>開けたら true</returns>
    public bool OpenRecentFile(RecentFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (Modes.FirstOrDefault(m => m.Id == file.ModeId) is not IFileCommandMode mode)
        {
            ForgetRecentFile(file, $"開けるモードがないため、一覧から外しました：{file.FileName}");
            return false;
        }

        if (!FileExists(file.Path))
        {
            ForgetRecentFile(file, $"ファイルが見つからないため、一覧から外しました：{file.FileName}");
            return false;
        }

        SwitchTo(file.ModeId);
        return mode.OpenRecentFile(file.Path);
    }

    /// <summary>最近使ったファイルの一覧を空にする。</summary>
    public void ClearRecentFiles()
    {
        _recentFiles.Clear();
        SaveRecentFiles();
        ClearRecentFilesCommand.RaiseCanExecuteChanged();
        Report("最近使ったファイルの一覧を消去しました");
    }

    private void InitializeFileCommands()
    {
        FileNewCommand = new RelayCommand(() => ExecuteFile(FileCommand.New), () => CanExecuteFile(FileCommand.New));
        FileOpenCommand = new RelayCommand(() => ExecuteFile(FileCommand.Open), () => CanExecuteFile(FileCommand.Open));
        FileSaveCommand = new RelayCommand(() => ExecuteFile(FileCommand.Save), () => CanExecuteFile(FileCommand.Save));
        FileSaveAsCommand = new RelayCommand(() => ExecuteFile(FileCommand.SaveAs), () => CanExecuteFile(FileCommand.SaveAs));
        FileExportCommand = new RelayCommand(() => ExecuteFile(FileCommand.Export), () => CanExecuteFile(FileCommand.Export));
        ClearRecentFilesCommand = new RelayCommand(ClearRecentFiles, () => _recentFiles.Items.Count > 0);

        foreach (IModeModule mode in Modes)
        {
            if (mode is IFileCommandMode files)
            {
                string modeId = mode.Id;
                files.FileUsed += (_, path) => OnFileUsed(path, modeId);
            }
        }
    }

    private void LoadRecentFiles(AppSettings settings) => _recentFiles = RecentFileList.Load(settings.RecentFiles);

    private void OnFileUsed(string path, string modeId)
    {
        if (_recentFiles.Add(path, modeId))
        {
            SaveRecentFiles();
            ClearRecentFilesCommand.RaiseCanExecuteChanged();
        }
    }

    private void ForgetRecentFile(RecentFile file, string message)
    {
        _recentFiles.Remove(file.Path);
        SaveRecentFiles();
        ClearRecentFilesCommand.RaiseCanExecuteChanged();
        Report(message);
    }

    private void SaveRecentFiles()
    {
        _appSettings.RecentFiles = _recentFiles.Export();
        _settings.Save(ModeIds.App, _appSettings);
    }

    /// <summary>キー割り当てのコマンドIDから操作へ。ファイルの操作でなければ null。</summary>
    private static FileCommand? FileCommandOf(string commandId) => commandId switch
    {
        "File.New" => FileCommand.New,
        "File.Open" => FileCommand.Open,
        "File.Save" => FileCommand.Save,
        "File.SaveAs" => FileCommand.SaveAs,
        "File.Export" => FileCommand.Export,
        _ => null,
    };
}
