using System.Windows;
using Microsoft.Win32;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Shared.Wpf.Services;

/// <summary>Windows 標準のダイアログを使った IDialogService の実装。</summary>
public sealed class WpfDialogService : IDialogService
{
    private readonly Func<Window?> _owner;
    private readonly IAppLogger _logger;

    /// <summary>作成する。</summary>
    /// <param name="owner">ダイアログの親ウィンドウを返す処理</param>
    /// <param name="logger">失敗のエラーを出したときに残すログ（null なら残さない）</param>
    public WpfDialogService(Func<Window?> owner, IAppLogger? logger = null)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, Multiselect = multiselect };
        return dialog.ShowDialog(_owner()) == true ? dialog.FileNames : Array.Empty<string>();
    }

    /// <inheritdoc />
    public string? SaveFile(string title, string filter, string defaultFileName)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = filter, FileName = defaultFileName, OverwritePrompt = true };
        return dialog.ShowDialog(_owner()) == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog(_owner()) == true ? dialog.FolderName : null;
    }

    /// <inheritdoc />
    public bool Confirm(string title, string message)
    {
        Window? owner = _owner();
        MessageBoxResult result = owner is null
            ? MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question)
            : MessageBox.Show(owner, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question);
        return result == MessageBoxResult.Yes;
    }

    /// <inheritdoc />
    public SaveChoice AskSave(string title, string message) => ShowSaveChanges(title, message, null).Choice;

    /// <inheritdoc />
    public IReadOnlyList<int>? AskSaveMany(string title, string message, IReadOnlyList<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        SaveChangesWindow window = ShowSaveChanges(title, message, items);
        return UnsavedChangesPrompt.ToSelection(window.Choice, window.CheckedItems);
    }

    /// <inheritdoc />
    public void ShowError(string title, string message)
    {
        Window? owner = _owner();
        if (owner is null)
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <inheritdoc />
    public void ShowError(string title, string message, Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);

        // 画面には日本語の原因と対処だけを出すので、元の失敗は必ずログに残す（呼ぶ側が残していなくても調べられるように）
        _logger.Warn($"エラーを表示しました：{title}：{message}", error);
        var window = new ErrorWindow(title, FailureExplainer.Compose(message, error), FailureExplainer.TechnicalDetail(error));
        Window? owner = _owner();
        if (owner is not null && owner.IsVisible)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
    }

    private SaveChangesWindow ShowSaveChanges(string title, string message, IReadOnlyList<string>? items)
    {
        var window = new SaveChangesWindow(title, message, items);
        Window? owner = _owner();
        if (owner is not null && owner.IsVisible)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
        return window;
    }
}
