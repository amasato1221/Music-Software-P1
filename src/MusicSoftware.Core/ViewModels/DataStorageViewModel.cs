using System.Globalization;
using System.Text.Json.Nodes;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.ViewModels;

/// <summary>「データと容量」の画面が使う部品（画面側が OS に合ったものを渡す）。</summary>
public sealed class DataStorageServices
{
    /// <summary>データの種類（<see cref="DataCategories.Create"/>）</summary>
    public required IReadOnlyList<DataCategory> Categories { get; init; }

    /// <summary>確認・ファイルの選択</summary>
    public required IDialogService Dialogs { get; init; }

    /// <summary>画面のスレッドへ戻す</summary>
    public required IUiDispatcher Dispatcher { get; init; }

    /// <summary>次の起動で行う設定の変更</summary>
    public required PendingSettingsChange Pending { get; init; }

    /// <summary>設定のフォルダ（AppPaths.RoamingData）</summary>
    public required string SettingsFolder { get; init; }

    /// <summary>アプリの版（書き出すまとめに入れる）</summary>
    public required string AppVersion { get; init; }

    /// <summary>今の設定を保存してから settings.json の中身を返す（なければ null）</summary>
    public required Func<JsonObject?> ReadCurrentSettings { get; init; }

    /// <summary>フォルダを開いて見せる（エクスプローラー・Finder）</summary>
    public Action<string> Reveal { get; init; } = _ => { };

    /// <summary>容量を数える（既定は <see cref="FolderUsageCalculator.Measure"/>）</summary>
    public Func<string, IReadOnlyCollection<string>, FolderUsage> Measure { get; init; } =
        (folder, exclude) => FolderUsageCalculator.Measure(folder, exclude);

    /// <summary>中身を消す（既定は <see cref="DataFolderCleaner.DeleteContents"/>）</summary>
    public Func<string, Func<string, bool>?, CleanResult> Clean { get; init; } = DataFolderCleaner.DeleteContents;

    /// <summary>そのフォルダがあるドライブの空き容量（バイト。分からなければ null）</summary>
    public Func<string, long?> FreeSpace { get; init; } = DriveFreeSpace.Of;

    /// <summary>今の時刻</summary>
    public Func<DateTime> Now { get; init; } = () => DateTime.Now;

    /// <summary>裏で動かす（容量を数えるのは時間がかかるため）</summary>
    public Func<Action, Task> RunInBackground { get; init; } = Task.Run;

    /// <summary>ログ</summary>
    public IAppLogger Logger { get; init; } = NullLogger.Instance;
}

/// <summary>「データと容量」の 1 行（データの種類ごと）。</summary>
public sealed class DataCategoryRow : ObservableObject
{
    private FolderUsage? _usage;

    internal DataCategoryRow(DataCategory category, Action<DataCategoryRow> open, Action<DataCategoryRow> delete, Func<bool> busy)
    {
        Category = category;
        OpenCommand = new RelayCommand(() => open(this));
        DeleteCommand = new RelayCommand(() => delete(this), () => category.CanDelete && !busy() && _usage is { Files: > 0 });
    }

    /// <summary>データの種類</summary>
    public DataCategory Category { get; }

    /// <summary>名前</summary>
    public string Name => Category.Name;

    /// <summary>置き場所</summary>
    public string Folder => Category.Folder;

    /// <summary>説明</summary>
    public string Description => Category.Description;

    /// <summary>「削除」を出すか（取り直せるものだけ）</summary>
    public bool CanDelete => Category.CanDelete;

    /// <summary>使っている容量（数え終わるまで null）</summary>
    public FolderUsage? Usage
    {
        get => _usage;
        internal set
        {
            if (SetProperty(ref _usage, value))
            {
                OnPropertyChanged(nameof(SizeText));
                DeleteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>容量の文（数えている間は「計算中…」）</summary>
    public string SizeText => _usage?.Describe() ?? "計算中…";

    /// <summary>フォルダを開く</summary>
    public RelayCommand OpenCommand { get; }

    /// <summary>中身を消す（確認つき）</summary>
    public RelayCommand DeleteCommand { get; }
}

/// <summary>
/// 「データと容量」の画面（設定 → データと容量…、Issue #183）。データの種類ごとの置き場所と容量、フォルダを開く、
/// 取り直せるもの（AI モデル・ログ）の削除、設定を初期値に戻す、設定のまとめの書き出し・読み込み。
/// 初期値に戻す・読み込むは次の起動で反映する（<see cref="PendingSettingsChange"/>）。
/// </summary>
public sealed class DataStorageViewModel : ObservableObject
{
    /// <summary>確認などの窓の見出し</summary>
    public const string DialogTitle = "データと容量";

    /// <summary>初期値に戻す前の確認</summary>
    public const string ResetConfirmMessage =
        "設定を初期値に戻しますか？\n\n" +
        "音声の出力・表示の大きさ・キー割り当て・各画面の設定などが最初の状態になります。" +
        "録音・曲・音色・キットは消しません。不具合の情報を送るかの選択、利用上の注意への同意、受け取る版、スマホの合言葉はそのままです。\n\n" +
        "次にアプリを起動したときに戻します。今の設定は設定のフォルダの backup にコピーを残します。";

    private readonly DataStorageServices _services;
    private string? _statusText;
    private string? _totalText;
    private string? _freeSpaceText;
    private bool _isBusy;

    /// <summary>作成する（容量は <see cref="RefreshAsync"/> で数える）。</summary>
    public DataStorageViewModel(DataStorageServices services)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        Rows = services.Categories.Select(c => new DataCategoryRow(c, Open, Delete, () => _isBusy)).ToList();
        RefreshCommand = new RelayCommand(() => _ = RefreshAsync(), () => !_isBusy);
        ResetCommand = new RelayCommand(RequestReset);
        ExportCommand = new RelayCommand(Export);
        ImportCommand = new RelayCommand(Import);
        CancelPendingCommand = new RelayCommand(CancelPending, () => HasPending);
    }

    /// <summary>データの種類ごとの行</summary>
    public IReadOnlyList<DataCategoryRow> Rows { get; }

    /// <summary>合計の容量の文（数え終わるまで null）</summary>
    public string? TotalText
    {
        get => _totalText;
        private set => SetProperty(ref _totalText, value);
    }

    /// <summary>録音などを置くドライブの空き容量の文（分からなければ null）</summary>
    public string? FreeSpaceText
    {
        get => _freeSpaceText;
        private set => SetProperty(ref _freeSpaceText, value);
    }

    /// <summary>最後にしたことの結果</summary>
    public string? StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>次の起動で行う変更の説明（なければ null）</summary>
    public string? PendingText => _services.Pending.Pending switch
    {
        PendingSettingsKind.Reset => "次にアプリを起動したときに、設定を初期値に戻します。",
        PendingSettingsKind.Import => "次にアプリを起動したときに、読み込んだ設定を反映します。",
        _ => null,
    };

    /// <summary>次の起動で行う変更があるか</summary>
    public bool HasPending => PendingText is not null;

    /// <summary>容量を数えているか</summary>
    public bool IsBusy => _isBusy;

    /// <summary>数え直す</summary>
    public RelayCommand RefreshCommand { get; }

    /// <summary>設定を初期値に戻す（確認つき、次の起動で反映）</summary>
    public RelayCommand ResetCommand { get; }

    /// <summary>設定のまとめを書き出す</summary>
    public RelayCommand ExportCommand { get; }

    /// <summary>設定のまとめを読み込む（確認つき、次の起動で反映）</summary>
    public RelayCommand ImportCommand { get; }

    /// <summary>次の起動で行う変更を取り消す</summary>
    public RelayCommand CancelPendingCommand { get; }

    /// <summary>すべての種類の容量を裏で数える。</summary>
    public async Task RefreshAsync()
    {
        if (_isBusy)
        {
            return;
        }

        SetBusy(true);
        foreach (DataCategoryRow row in Rows)
        {
            row.Usage = null;
        }

        TotalText = null;
        var results = new FolderUsage[Rows.Count];
        long? free = null;
        try
        {
            await _services.RunInBackground(() =>
            {
                for (int i = 0; i < Rows.Count; i++)
                {
                    results[i] = MeasureSafely(Rows[i].Category);
                }

                free = FreeSpaceSafely(Rows[0].Folder);
            }).ConfigureAwait(false);
        }
        finally
        {
            _services.Dispatcher.Post(() =>
            {
                for (int i = 0; i < Rows.Count; i++)
                {
                    Rows[i].Usage = results[i] ?? FolderUsage.Missing;
                }

                TotalText = "合計 " + ByteSize.Format(results.Where(r => r is not null).Sum(r => r.Bytes));
                FreeSpaceText = free is long bytes ? $"空き容量（録音などを置くドライブ）: {ByteSize.Format(bytes)}" : null;
                SetBusy(false);
            });
        }
    }

    private FolderUsage MeasureSafely(DataCategory category)
    {
        try
        {
            return _services.Measure(category.Folder, DataCategories.NestedFoldersOf(_services.Categories, category));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _services.Logger.Warn($"「{category.Name}」の容量を数えられませんでした", ex);
            return FolderUsage.Missing;
        }
    }

    private long? FreeSpaceSafely(string folder)
    {
        try
        {
            return _services.FreeSpace(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _services.Logger.Warn("空き容量を調べられませんでした", ex);
            return null;
        }
    }

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        OnPropertyChanged(nameof(IsBusy));
        RefreshCommand.RaiseCanExecuteChanged();
        foreach (DataCategoryRow row in Rows)
        {
            row.DeleteCommand.RaiseCanExecuteChanged();
        }
    }

    private void Open(DataCategoryRow row)
    {
        try
        {
            Directory.CreateDirectory(row.Folder); // まだないときも開けるように作る
            _services.Reveal(row.Folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _services.Logger.Warn($"「{row.Name}」のフォルダを開けませんでした", ex);
            _services.Dialogs.ShowError(DialogTitle, $"フォルダを開けませんでした。\n{row.Folder}", ex);
        }
    }

    private void Delete(DataCategoryRow row)
    {
        // 押せるのは数え終わってファイルがあるときだけなので、容量の文は数えた結果になる
        if (!_services.Dialogs.Confirm(DialogTitle, $"「{row.Name}」（{row.SizeText}）を削除しますか？\n\n{row.Description}"))
        {
            return;
        }

        CleanResult result;
        try
        {
            result = _services.Clean(row.Folder, KeepWhenCleaning(row.Category));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _services.Logger.Warn($"「{row.Name}」を削除できませんでした", ex);
            _services.Dialogs.ShowError(DialogTitle, $"「{row.Name}」を削除できませんでした。", ex);
            return;
        }

        _services.Logger.Info($"「{row.Name}」を削除しました（{result.Deleted} ファイル、失敗 {result.Failed}）");
        StatusText = result.Failed > 0
            ? $"「{row.Name}」を削除しました（{ByteSize.Format(result.FreedBytes)} 空きました）。使用中などで消せなかったファイルが {result.Failed} 件あります。"
            : $"「{row.Name}」を削除しました（{ByteSize.Format(result.FreedBytes)} 空きました）。";
        _ = RefreshAsync();
    }

    /// <summary>消すときに残すファイル（ログは今日の分を残す）。</summary>
    private Func<string, bool>? KeepWhenCleaning(DataCategory category)
    {
        if (category.Id != DataCategories.Logs)
        {
            return null;
        }

        string today = LogFiles.PathFor(category.Folder, DateOnly.FromDateTime(_services.Now()));
        return path => FolderUsageCalculator.PathComparer.Equals(Path.GetFullPath(path), Path.GetFullPath(today));
    }

    private void RequestReset()
    {
        if (!_services.Dialogs.Confirm(DialogTitle, ResetConfirmMessage))
        {
            return;
        }

        try
        {
            _services.Pending.RequestReset();
            StatusText = "アプリを閉じて開き直すと、設定が初期値に戻ります。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _services.Logger.Warn("初期値に戻す予約ができませんでした", ex);
            _services.Dialogs.ShowError(DialogTitle, "設定を初期値に戻す準備ができませんでした。", ex);
        }

        OnPendingChanged();
    }

    private void Export()
    {
        string? path = _services.Dialogs.SaveFile("設定を書き出す", SettingsPackage.DialogFilter, SettingsPackage.DefaultFileName(_services.Now()));
        if (path is null)
        {
            return;
        }

        try
        {
            int files = SettingsPackage.Export(_services.SettingsFolder, _services.ReadCurrentSettings(), path, _services.AppVersion, _services.Now());
            StatusText = $"設定を書き出しました（音色・キット {files} ファイル）。別の PC では「設定を読み込む…」で読み込めます。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _services.Logger.Warn("設定を書き出せませんでした", ex);
            _services.Dialogs.ShowError(DialogTitle, "設定を書き出せませんでした。", ex);
        }
    }

    private void Import()
    {
        IReadOnlyList<string> files = _services.Dialogs.OpenFiles("設定を読み込む", SettingsPackage.DialogFilter, multiselect: false);
        if (files.Count == 0)
        {
            return;
        }

        try
        {
            SettingsPackageInfo info = SettingsPackage.Inspect(files[0]);
            if (!_services.Dialogs.Confirm(DialogTitle, DescribeImport(info)))
            {
                return;
            }

            _services.Pending.RequestImport(files[0]);
            StatusText = "アプリを閉じて開き直すと、読み込んだ設定になります。";
        }
        catch (SettingsPackageException ex)
        {
            _services.Logger.Warn("設定のまとめを読み込めませんでした", ex);
            _services.Dialogs.ShowError(DialogTitle, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _services.Logger.Warn("設定のまとめを読み込めませんでした", ex);
            _services.Dialogs.ShowError(DialogTitle, "設定のまとめを読み込めませんでした。", ex);
        }

        OnPendingChanged();
    }

    /// <summary>読み込む前の確認の文。</summary>
    internal static string DescribeImport(SettingsPackageInfo info)
    {
        string created = info.CreatedLocal is DateTime t ? t.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture) : "不明";
        return "この設定のまとめを読み込みますか？\n\n" +
            $"書き出した日時: {created}（版 {info.AppVersion}）\n" +
            $"設定: {(info.HasSettings ? "あり" : "なし")}、音色・キット: {info.FileCount} ファイル\n\n" +
            "次にアプリを起動したときに反映します。設定は読み込んだものに置き換わり、同じ名前の音色・キットは上書きします。" +
            "出力デバイス・MIDI・ウィンドウの位置など、この PC だけの設定はそのままです。今の設定は backup にコピーを残します。";
    }

    private void CancelPending()
    {
        try
        {
            _services.Pending.Cancel();
            StatusText = "次の起動での変更を取り消しました。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _services.Logger.Warn("設定の変更の予約を取り消せませんでした", ex);
            _services.Dialogs.ShowError(DialogTitle, "取り消せませんでした。");
        }

        OnPendingChanged();
    }

    private void OnPendingChanged()
    {
        OnPropertyChanged(nameof(PendingText));
        OnPropertyChanged(nameof(HasPending));
        CancelPendingCommand.RaiseCanExecuteChanged();
    }
}
