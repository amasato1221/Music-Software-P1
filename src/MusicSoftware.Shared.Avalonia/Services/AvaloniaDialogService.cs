using Avalonia.Controls;
using Avalonia.Platform.Storage;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Shared.Avalonia.Services;

/// <summary>
/// OS 標準のファイル選択と自前のメッセージボックスを使った IDialogService の実装（WPF 版の WpfDialogService と同じ役割）。
/// 約束事が同期のため、<see cref="ModalRunner"/> で閉じるまで待つ。親のウィンドウがないときはファイル選択を出さない（キャンセル扱い）。
/// </summary>
public sealed class AvaloniaDialogService : IDialogService
{
    private readonly Func<Window?> _owner;
    private readonly IAppLogger _logger;

    /// <summary>作成する。</summary>
    /// <param name="owner">ダイアログの親ウィンドウを返す処理</param>
    /// <param name="logger">失敗のエラーを出したときに残すログ（null なら残さない）</param>
    public AvaloniaDialogService(Func<Window?> owner, IAppLogger? logger = null)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>ファイルの種類の絞り込みを Avalonia の形にする。</summary>
    public static List<FilePickerFileType> ToFileTypes(string? filter) =>
        FileDialogFilter.Parse(filter).Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns.ToList() }).ToList();

    /// <summary>選ばれたファイル・フォルダのうち、PC 上の場所が分かるものだけを返す。</summary>
    public static IReadOnlyList<string> ToLocalPaths(IEnumerable<IStorageItem>? items) =>
        OnlyLocal(items?.Select(i => i.TryGetLocalPath()));

    /// <summary>選ばれたファイルの PC 上の場所。選ばれていない・場所が分からないときは null。</summary>
    public static string? LocalPathOf(IStorageItem? item) => item?.TryGetLocalPath();

    /// <summary>場所の一覧から、分からないもの（null・空）を除く。一覧がなければ空。</summary>
    public static IReadOnlyList<string> OnlyLocal(IEnumerable<string?>? paths) =>
        paths?.Where(p => !string.IsNullOrEmpty(p)).Select(p => p!).ToList() ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <inheritdoc />
    public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect)
    {
        IStorageProvider? storage = _owner()?.StorageProvider;
        if (storage is null)
        {
            return Array.Empty<string>();
        }

        return ModalRunner.Run(async () => ToLocalPaths(await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = multiselect,
            FileTypeFilter = ToFileTypes(filter),
        })));
    }

    /// <inheritdoc />
    public string? SaveFile(string title, string filter, string defaultFileName)
    {
        IStorageProvider? storage = _owner()?.StorageProvider;
        if (storage is null)
        {
            return null;
        }

        return ModalRunner.Run(async () =>
        {
            IStorageFile? file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = title,
                SuggestedFileName = defaultFileName,
                FileTypeChoices = ToFileTypes(filter),
                DefaultExtension = FileDialogFilter.DefaultExtension(FileDialogFilter.Parse(filter)),
                ShowOverwritePrompt = true,
            });
            return LocalPathOf(file);
        });
    }

    /// <inheritdoc />
    public string? PickFolder(string title)
    {
        IStorageProvider? storage = _owner()?.StorageProvider;
        if (storage is null)
        {
            return null;
        }

        return ModalRunner.Run(async () =>
        {
            IReadOnlyList<IStorageFolder> folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
            return ToLocalPaths(folders).FirstOrDefault();
        });
    }

    /// <inheritdoc />
    public bool Confirm(string title, string message) =>
        ModalRunner.Run(() => MessageWindow.ShowAsync(_owner(), title, message, MessageKind.Question));

    /// <inheritdoc />
    public SaveChoice AskSave(string title, string message) =>
        ModalRunner.Run(() => SaveChangesWindow.ShowAsync(_owner(), title, message, null)).Choice;

    /// <inheritdoc />
    public IReadOnlyList<int>? AskSaveMany(string title, string message, IReadOnlyList<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        SaveChangesWindow window = ModalRunner.Run(() => SaveChangesWindow.ShowAsync(_owner(), title, message, items));
        return UnsavedChangesPrompt.ToSelection(window.Choice, window.CheckedItems);
    }

    /// <inheritdoc />
    public void ShowError(string title, string message) =>
        ModalRunner.Run(() => MessageWindow.ShowAsync(_owner(), title, message, MessageKind.Error));

    /// <inheritdoc />
    public void ShowError(string title, string message, Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);

        // 画面には日本語の原因と対処だけを出すので、元の失敗は必ずログに残す（呼ぶ側が残していなくても調べられるように）
        _logger.Warn($"エラーを表示しました：{title}：{message}", error);
        string text = FailureExplainer.Compose(message, error);
        string detail = FailureExplainer.TechnicalDetail(error);
        ModalRunner.Run(() => MessageWindow.ShowAsync(_owner(), title, text, MessageKind.Error, detail));
    }
}
