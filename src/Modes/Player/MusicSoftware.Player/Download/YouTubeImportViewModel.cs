using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Player.Download;

/// <summary>
/// 「URLから取り込み」画面の ViewModel。UI スレッドからだけ呼ぶこと（yt-dlp の出力は UI スレッドへ移してから処理する）。
/// </summary>
public sealed class YouTubeImportViewModel : ObservableObject, IDisposable
{
    /// <summary>設定の区画</summary>
    public const string SettingsSection = "player.youtube";

    /// <summary>利用上の注意（初回の同意のあとは画面に出さず、「ヘルプ → 利用上の注意」で読める）</summary>
    public const string NoticeText =
        "自分が権利を持つ動画、または権利者がダウンロードを許可している動画だけに使ってください。"
        + "YouTube の利用規約はダウンロードを原則禁じています。違法にアップロードされたものと知りながらのダウンロードは、私的利用でも違法になることがあります（著作権法）。";

    /// <summary>初回の同意を求める文</summary>
    public const string ConsentMessage =
        NoticeText + "\n\n上記を理解し、権利を持つ（または許可された）動画だけに使うことに同意しますか？";

    /// <summary>失敗したときに添える助言</summary>
    public const string FailureHint = "YouTube 側の変更が原因のことがあります。「yt-dlp を更新」を押してからもう一度試してください。";

    /// <summary>年齢制限のある動画で取り込めなかったときの知らせ</summary>
    public const string AgeRestrictedMessage =
        "年齢制限のある動画は取り込めません（YouTube へのログインが必要なため）。";

    /// <summary>失敗の報告の種類（Sentry のタグ category）</summary>
    public const string ReportCategory = "youtube-import";

    private const string DialogTitle = "URLから取り込み";

    private readonly ModeContext _context;
    private readonly YouTubeImportDependencies _deps;
    private readonly YtDlpService _service;
    private readonly Action<IReadOnlyList<string>> _addToPlaylist;
    private readonly YouTubeImportSettings _settings;
    private CancellationTokenSource? _cancel;
    private IBackgroundTask? _task;
    private string _url = string.Empty;
    private string _urlError = string.Empty;
    private DownloadFormat _format;
    private string _saveFolder;
    private bool _isBusy;
    private double _progressPercent;
    private bool _isIndeterminate;
    private string _statusText = string.Empty;
    private string? _lastSavedPath;
    private bool _disposed;

    /// <summary>作成する。前回の設定（保存先・形式・同意）を読み込む。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="deps">部品</param>
    /// <param name="addToPlaylist">音声を保存したときにプレイリストへ追加する処理</param>
    /// <param name="os">動いている OS（形式の選択肢を決める。省くと今の OS。テストで Mac を確かめるために渡せる）</param>
    public YouTubeImportViewModel(ModeContext context, YouTubeImportDependencies deps, Action<IReadOnlyList<string>> addToPlaylist, OsKind? os = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _deps = deps ?? throw new ArgumentNullException(nameof(deps));
        _addToPlaylist = addToPlaylist ?? throw new ArgumentNullException(nameof(addToPlaylist));
        _service = new YtDlpService(deps, context.Logger);

        _settings = context.Settings.Load<YouTubeImportSettings>(SettingsSection);
        FormatChoices = DownloadFormats.ChoicesFor(os ?? OsInfo.Current);
        // 定義にない値や、この OS で使えない形式（Mac の MP3）が保存されていたら M4A にする
        _format = Enum.IsDefined(_settings.Format) && FormatChoices.Contains(_settings.Format) ? _settings.Format : DownloadFormat.AudioM4a;
        _saveFolder = string.IsNullOrWhiteSpace(_settings.SaveFolder) ? deps.DefaultSaveFolder : _settings.SaveFolder;

        DownloadCommand = new RelayCommand(() => _ = DownloadAsync(), () => CanDownload);
        CancelCommand = new RelayCommand(Cancel, () => _isBusy);
        UpdateNowCommand = new RelayCommand(() => _ = UpdateNowAsync(), () => !_isBusy);
        ChangeFolderCommand = new RelayCommand(ChangeFolder, () => !_isBusy);
        OpenFolderCommand = new RelayCommand(OpenFolder);
    }

    // ───────────── 表示する値 ─────────────

    /// <summary>貼り付けたリンク</summary>
    public string Url
    {
        get => _url;
        set
        {
            if (SetProperty(ref _url, value ?? string.Empty))
            {
                UrlError = _url.Trim().Length == 0 || YouTubeUrl.TryNormalize(_url, out _, out _)
                    ? string.Empty
                    : "YouTube の動画のリンク（youtube.com/watch?v=… または youtu.be/…）を貼り付けてください。";
                OnPropertyChanged(nameof(CanDownload));
                DownloadCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>リンクの誤りの説明（正しければ空）</summary>
    public string UrlError
    {
        get => _urlError;
        private set => SetProperty(ref _urlError, value);
    }

    /// <summary>取り込む形式</summary>
    public DownloadFormat Format
    {
        get => _format;
        set => SetProperty(ref _format, value);
    }

    /// <summary>形式の選択肢</summary>
    public IReadOnlyList<DownloadFormat> FormatChoices { get; }

    /// <summary>保存先</summary>
    public string SaveFolder
    {
        get => _saveFolder;
        private set => SetProperty(ref _saveFolder, value);
    }

    /// <summary>処理中か</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            // Begin（false→true）と End（true→false）からだけ呼ぶので、値は必ず変わる
            _isBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanDownload));
            DownloadCommand.RaiseCanExecuteChanged();
            CancelCommand.RaiseCanExecuteChanged();
            UpdateNowCommand.RaiseCanExecuteChanged();
            ChangeFolderCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>取り込みを始められるか（処理中でなく、リンクが正しい）</summary>
    public bool CanDownload => !_isBusy && YouTubeUrl.TryNormalize(_url, out _, out _);

    /// <summary>進み具合（0～100）</summary>
    public double ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    /// <summary>進み具合が分からないか（変換中など）</summary>
    public bool IsIndeterminate
    {
        get => _isIndeterminate;
        private set => SetProperty(ref _isIndeterminate, value);
    }

    /// <summary>状態の説明</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>yt-dlp の版数の表示</summary>
    public string VersionText => _service.CurrentVersion is { } v ? $"yt-dlp {v}" : "yt-dlp（版数は取り込み時に確認します）";

    /// <summary>最後に保存したファイル</summary>
    public string? LastSavedPath
    {
        get => _lastSavedPath;
        private set => SetProperty(ref _lastSavedPath, value);
    }

    /// <summary>注意事項に同意済みか</summary>
    public bool ConsentAccepted => _settings.ConsentAccepted;

    // ───────────── 操作 ─────────────

    /// <summary>取り込む</summary>
    public RelayCommand DownloadCommand { get; }

    /// <summary>中止する</summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>yt-dlp を今すぐ更新する</summary>
    public RelayCommand UpdateNowCommand { get; }

    /// <summary>保存先を変える</summary>
    public RelayCommand ChangeFolderCommand { get; }

    /// <summary>保存先（最後に保存したファイル）をエクスプローラーで開く</summary>
    public RelayCommand OpenFolderCommand { get; }

    /// <summary>
    /// 注意事項への同意を確かめる。同意済みならすぐ true。未同意なら確認を出し、同意されたら覚えて true。
    /// 画面を開く前と、取り込みを始める前に呼ぶ。
    /// </summary>
    public bool EnsureConsent()
    {
        if (_settings.ConsentAccepted)
        {
            return true;
        }

        if (!_context.Dialogs.Confirm(DialogTitle, ConsentMessage))
        {
            return false;
        }

        _settings.ConsentAccepted = true;
        OnPropertyChanged(nameof(ConsentAccepted));
        SaveState();
        return true;
    }

    /// <summary>音声を取り込むときに使う量の目安（変換の一時ファイルを含めて 300 MB）</summary>
    internal const long AudioEstimateBytes = 300 * FreeSpaceCheck.MB;

    /// <summary>動画を取り込むときに使う量の目安（2 GB）</summary>
    internal const long VideoEstimateBytes = 2048 * FreeSpaceCheck.MB;

    /// <summary>形式ごとの、取り込みに使う量の目安。</summary>
    internal static long EstimatedBytes(DownloadFormat format) =>
        format == DownloadFormat.VideoMp4 ? VideoEstimateBytes : AudioEstimateBytes;

    /// <summary>取り込む。音声はプレイリストに追加し、動画は保存先を開く。</summary>
    public async Task DownloadAsync()
    {
        if (!CanDownload || !EnsureConsent())
        {
            return;
        }

        YouTubeUrl.TryNormalize(_url, out string videoId, out string url);
        DownloadFormat format = _format;
        string folder = _saveFolder;

        // 長さは取り込むまで分からないので、形式ごとの目安で確かめる（Issue #183）
        if (!FreeSpaceCheck.ConfirmEnough(_context.FreeSpace, _context.Dialogs, DialogTitle, "取り込み", folder, EstimatedBytes(format)))
        {
            return;
        }

        CancellationToken token = Begin("準備しています…", "URL 取り込み");
        try
        {
            if (!await PrepareAsync(token))
            {
                ReportFailure(videoId, url, format, StatusText, null);
                return;
            }

            if (DownloadRules.ShouldCheckUpdate(_settings.LastUpdateCheck, _deps.Time.GetUtcNow()))
            {
                StatusText = "yt-dlp の更新を確かめています…";
                await RunUpdateAsync(token, quiet: true);
            }

            StatusText = "ダウンロードしています…";
            YtDlpDownloadResult result = await _service.DownloadAsync(
                url, format, folder, line => _context.Dispatcher.Post(() => OnLine(line)), token);
            Finish(result, videoId, url, format);
        }
        catch (OperationCanceledException)
        {
            int removed = _service.CleanLeftovers(folder, videoId);
            StatusText = removed > 0 ? $"中止しました（作りかけのファイルを {removed} 個消しました）。" : "中止しました。";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _context.Logger.Error("YouTube の取り込みに失敗しました", ex);
            StatusText = FailureExplainer.Short("yt-dlp を動かせませんでした", ex);
            ReportFailure(videoId, url, format, ex.Message, null);
            _context.Dialogs.ShowError(DialogTitle, StatusText);
        }
        finally
        {
            End();
        }
    }

    /// <summary>yt-dlp を今すぐ更新する。</summary>
    public async Task UpdateNowAsync()
    {
        if (_isBusy)
        {
            return;
        }

        CancellationToken token = Begin("yt-dlp を更新しています…", "yt-dlp の更新");
        try
        {
            if (await PrepareAsync(token))
            {
                await RunUpdateAsync(token, quiet: false);
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = "中止しました。";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _context.Logger.Error("yt-dlp の更新に失敗しました", ex);
            StatusText = FailureExplainer.Short("yt-dlp を更新できませんでした", ex);
        }
        finally
        {
            End();
        }
    }

    /// <summary>処理を中止する。</summary>
    public void Cancel() => _cancel?.Cancel();

    /// <summary>設定を保存する。</summary>
    public void SaveState()
    {
        _settings.Format = _format;
        _settings.SaveFolder = _saveFolder == _deps.DefaultSaveFolder ? null : _saveFolder;
        _context.Settings.Save(SettingsSection, _settings);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Cancel();
    }

    // ───────────── 内部処理 ─────────────

    // taskName はステータスバー・タスクバーに出す処理の名前（Issue #181）
    private CancellationToken Begin(string status, string taskName)
    {
        _cancel = new CancellationTokenSource();
        _task = _context.Tasks.Start(taskName);
        ProgressPercent = 0;
        IsIndeterminate = true;
        StatusText = status;
        IsBusy = true;
        return _cancel.Token;
    }

    private void End()
    {
        _task!.Dispose();   // 最後まで終わったときは Complete 済み（Dispose は何もしない）
        _task = null;
        IsBusy = false;
        IsIndeterminate = false;
        _cancel!.Dispose();   // Begin で必ず作っている
        _cancel = null;
        OnPropertyChanged(nameof(VersionText));
    }

    /// <summary>ツールをそろえる。足りなければ知らせて false。</summary>
    private async Task<bool> PrepareAsync(CancellationToken token)
    {
        string? problem = await _service.PrepareAsync(token);
        OnPropertyChanged(nameof(VersionText));
        if (problem is null)
        {
            return true;
        }

        StatusText = problem;
        _context.Dialogs.ShowError(DialogTitle, problem);
        return false;
    }

    /// <summary>yt-dlp を更新する。quiet のときは失敗しても知らせずに続ける（取り込み前の自動更新）。</summary>
    private async Task RunUpdateAsync(CancellationToken token, bool quiet)
    {
        YtDlpUpdateResult result;
        try
        {
            result = await _service.UpdateAsync(token);
        }
        catch (Exception ex) when (quiet && ex is not OperationCanceledException and not OutOfMemoryException)
        {
            _context.Logger.Warn("yt-dlp の自動更新に失敗しました", ex);
            result = new YtDlpUpdateResult(false, ex.Message);
        }

        _settings.LastUpdateCheck = _deps.Time.GetUtcNow();
        SaveState();
        OnPropertyChanged(nameof(VersionText));
        if (!quiet)
        {
            StatusText = result.Success
                ? $"更新を確かめました（{VersionText}）。{result.Message}"
                : $"yt-dlp を更新できませんでした。{result.Message}";
        }
    }

    /// <summary>yt-dlp の出力1行を画面に映す。</summary>
    private void OnLine(YtDlpLine line)
    {
        if (!_isBusy)
        {
            return;
        }

        switch (line)
        {
            case YtDlpProgressLine { Fraction: { } fraction }:
                IsIndeterminate = false;
                ProgressPercent = fraction * 100;
                StatusText = $"ダウンロードしています… {fraction * 100:0}%";
                _task!.Report(fraction);
                break;
            case YtDlpProgressLine:
                IsIndeterminate = true;
                StatusText = "ダウンロードしています…";
                _task!.Report(double.NaN);
                break;
            case YtDlpPostProcessLine:
                IsIndeterminate = true;
                StatusText = "変換しています…";
                _task!.Report(double.NaN);
                break;
        }
    }

    /// <summary>
    /// 失敗を作成者へ報告し（送るかどうかは不具合の送信の同意で決まる）、入力欄を空にする。
    /// 中止のときは呼ばない（同じリンクでやり直せるよう残す）。
    /// </summary>
    private void ReportFailure(string videoId, string url, DownloadFormat format, string? error, IReadOnlyList<string>? output)
    {
        var details = new Dictionary<string, string?>
        {
            ["url"] = url,
            ["format"] = format.ToString(),
            ["ytdlp_version"] = _service.CurrentVersion,
            ["error"] = error,
            ["ytdlp_output"] = output is null ? null : string.Join('\n', output),
        };
        _context.ProblemReporter.Report(new ProblemReport(
            ReportCategory, "YouTube取り込みの失敗: " + DownloadRules.ReportSummary(error, videoId), details));
        Url = string.Empty;
    }

    /// <summary>終わった後の処理。成功しても失敗しても入力欄は空にする。</summary>
    private void Finish(YtDlpDownloadResult result, string videoId, string url, DownloadFormat format)
    {
        if (!result.Success && DownloadRules.IsAgeRestricted(result.Error))
        {
            // YouTube 側の制限で不具合ではないため、更新の助言は出さず、報告もしない
            StatusText = AgeRestrictedMessage;
            Url = string.Empty;
            _context.Dialogs.ShowError(DialogTitle, StatusText);
            return;
        }

        if (!result.Success)
        {
            StatusText = $"ダウンロードできませんでした。{result.Error ?? "原因は分かりませんでした。"}\n{DownloadRules.FailureHintFor(result.Error, FailureHint)}";
            ReportFailure(videoId, url, format, result.Error, result.OutputTail);
            _context.Dialogs.ShowError(DialogTitle, StatusText);
            return;
        }

        Url = string.Empty;
        ProgressPercent = 100;
        LastSavedPath = result.SavedPath;
        _task!.Complete();
        if (result.SavedPath is null)
        {
            StatusText = "終わりましたが、保存したファイルを確かめられませんでした。保存先を開いて確かめてください。";
            return;
        }

        string name = Path.GetFileName(result.SavedPath);
        if (format.IsAudio())
        {
            _addToPlaylist([result.SavedPath]);
            StatusText = $"保存してプレイリストに追加しました: {name}";
        }
        else
        {
            StatusText = $"保存しました: {name}";
            _deps.OpenInExplorer(result.SavedPath);
        }

        _context.Status.Report($"取り込みました: {name}");
    }

    private void ChangeFolder()
    {
        string? folder = _context.Dialogs.PickFolder("保存先を選ぶ");
        if (!string.IsNullOrWhiteSpace(folder))
        {
            SaveFolder = folder;
            SaveState();
        }
    }

    private void OpenFolder()
    {
        try
        {
            _deps.CreateDirectory(_saveFolder);
            _deps.OpenInExplorer(_lastSavedPath is not null && _deps.FileExists(_lastSavedPath) ? _lastSavedPath : _saveFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Dialogs.ShowError(DialogTitle, "保存先を開けませんでした。", ex);
        }
    }
}
