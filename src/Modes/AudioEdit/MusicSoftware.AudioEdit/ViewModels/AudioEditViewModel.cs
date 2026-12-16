using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.AudioEdit.ViewModels;

/// <summary>
/// オーディオ編集画面の共通部分。音声ファイルを開く、波形、試聴（編集前・編集後）、確定、最初に戻す、WAV で保存する。
/// 編集の中身は切替ページ（<see cref="IAudioEditPage"/>）が受け持つ。
/// </summary>
public sealed class AudioEditViewModel : ObservableObject
{
    /// <summary>波形表示の区間の数</summary>
    public const int PeakCount = 1000;

    private readonly ClipPlayer _player;
    private readonly IAudioClipDecoder _decoder;
    private readonly IDialogService _dialogs;
    private readonly IStatusReporter _status;
    private readonly IAppLogger _logger;
    private readonly Func<Func<AudioClip>, Task<AudioClip>> _runInBackground;
    private readonly List<RelayCommand> _commands = new();
    private IAudioEditPage _selectedPage;
    private AudioClip? _original;
    private AudioClip? _clip;
    private string? _filePath;
    private float[] _peaks = Array.Empty<float>();
    private bool _isBusy;
    private string _busyMessage = string.Empty;
    private int _startFrame;
    private double _progress;
    private string _positionText = FormatTime(0);
    private bool _isPlaying;
    private bool _playingEdited;
    private readonly Func<bool> _ensureOutput;

    /// <summary>作成する。</summary>
    /// <param name="pages">切替ページ（1つ以上）</param>
    /// <param name="player">試聴用の再生器（共通ミキサーにつないだもの）</param>
    /// <param name="decoder">音声ファイルの読み込み</param>
    /// <param name="dialogs">ダイアログ</param>
    /// <param name="status">ステータスバー</param>
    /// <param name="logger">ログ</param>
    /// <param name="runInBackground">重い処理を計算用のスレッドで動かす（null なら Task.Run。テストでは同期で動かす）</param>
    /// <param name="ensureOutput">試聴の前に出力先のスピーカーを確かめる（鳴らせなければ false。null なら確かめない）</param>
    public AudioEditViewModel(
        IReadOnlyList<IAudioEditPage> pages,
        ClipPlayer player,
        IAudioClipDecoder decoder,
        IDialogService dialogs,
        IStatusReporter status,
        IAppLogger logger,
        Func<Func<AudioClip>, Task<AudioClip>>? runInBackground = null,
        Func<bool>? ensureOutput = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            throw new ArgumentException("ページを1つ以上渡してください。", nameof(pages));
        }

        Pages = pages;
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _decoder = decoder ?? throw new ArgumentNullException(nameof(decoder));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _runInBackground = runInBackground ?? (work => Task.Run(work));
        _ensureOutput = ensureOutput ?? (() => true);
        _selectedPage = pages[0];
        foreach (IAudioEditPage page in pages)
        {
            page.PropertyChanged += OnPagePropertyChanged;
            if (page is IUndoableEditPage undoable)
            {
                undoable.History = History;
            }
        }

        OpenCommand = Command(() => _ = OpenAsync(), () => !IsBusy);
        SaveAsCommand = Command(() => _ = SaveAsAsync(), () => !IsBusy && HasClip);
        PlayCommand = Command(() => _ = PlayEditedAsync(), () => !IsBusy && HasClip);
        PlayOriginalCommand = Command(PlayOriginal, () => !IsBusy && HasClip);
        StopCommand = Command(Stop, () => IsPlaying);
        ApplyCommand = Command(() => _ = ApplyAsync(), () => !IsBusy && SelectedPage.HasPendingEdits);
        RevertCommand = Command(Revert, () => !IsBusy && IsDirty);
        SeekCommand = new RelayCommand(p => Seek(p is double d ? d : 0), _ => HasClip);
        _commands.Add((RelayCommand)SeekCommand);
    }

    /// <summary>切替ページ</summary>
    public IReadOnlyList<IAudioEditPage> Pages { get; }

    /// <summary>
    /// 元に戻す・やり直しの履歴（Issue #171）。ページの操作と「編集を確定」「最初に戻す」を積む。
    /// 確定前の音は大きいため直近1回分だけ持つ（確定・最初に戻すのたびに、それより前の履歴は消す）。
    /// ファイルを開いた・保存したときも消す。
    /// </summary>
    public UndoHistory History { get; } = new();

    /// <summary>表示中のページ</summary>
    public IAudioEditPage SelectedPage
    {
        get => _selectedPage;
        set
        {
            if (value is null || !Pages.Contains(value))
            {
                return;
            }

            if (SetProperty(ref _selectedPage, value))
            {
                RaiseCommands();
            }
        }
    }

    /// <summary>編集中の音（確定済みの編集を含む。開いていなければ null）</summary>
    public AudioClip? Clip => _clip;

    /// <summary>音を開いているか</summary>
    public bool HasClip => _clip is not null;

    /// <summary>開いたファイルのパス</summary>
    public string? FilePath => _filePath;

    /// <summary>画面に出すファイル名</summary>
    public string FileName => _filePath is null ? "（ファイルを開いてください）" : Path.GetFileName(_filePath);

    /// <summary>波形（区間ごとの最大振幅 0～1）</summary>
    public float[] Peaks
    {
        get => _peaks;
        private set => SetProperty(ref _peaks, value);
    }

    /// <summary>長さの表示（例 1:23.4）</summary>
    public string DurationText => FormatTime(_clip?.DurationSeconds ?? 0);

    /// <summary>再生位置の表示</summary>
    public string PositionText
    {
        get => _positionText;
        private set => SetProperty(ref _positionText, value);
    }

    /// <summary>再生位置（0～1）</summary>
    public double Progress
    {
        get => _progress;
        private set => SetProperty(ref _progress, value);
    }

    /// <summary>試聴中か</summary>
    public bool IsPlaying
    {
        get => _isPlaying;
        private set
        {
            if (SetProperty(ref _isPlaying, value))
            {
                RaiseCommands();
            }
        }
    }

    /// <summary>重い処理（読み込み・計算・保存）の最中か</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            // 呼ぶ側（RunBusyAsync）が必ず交互に設定するため、毎回通知する
            _isBusy = value;
            OnPropertyChanged();
            RaiseCommands();
        }
    }

    /// <summary>重い処理の説明</summary>
    public string BusyMessage
    {
        get => _busyMessage;
        private set => SetProperty(ref _busyMessage, value);
    }

    /// <summary>保存していない編集があるか（確定した編集、またはページの未確定の編集）</summary>
    public bool IsDirty => _clip is not null && (!ReferenceEquals(_clip, _original) || Pages.Any(p => p.HasPendingEdits));

    /// <summary>ファイルを開く</summary>
    public ICommand OpenCommand { get; }

    /// <summary>編集後の音を WAV で保存する</summary>
    public ICommand SaveAsCommand { get; }

    /// <summary>編集後の音を試聴する（表示中のページの未確定の編集を含む）</summary>
    public ICommand PlayCommand { get; }

    /// <summary>編集前（確定済みの音）を試聴する</summary>
    public ICommand PlayOriginalCommand { get; }

    /// <summary>試聴を止める</summary>
    public ICommand StopCommand { get; }

    /// <summary>表示中のページの編集を確定する</summary>
    public ICommand ApplyCommand { get; }

    /// <summary>開いたときの音に戻す</summary>
    public ICommand RevertCommand { get; }

    /// <summary>再生位置を動かす（引数は 0～1 の double）</summary>
    public ICommand SeekCommand { get; }

    /// <summary>ファイルを選んで開く。</summary>
    public async Task OpenAsync()
    {
        if (IsBusy || !await ConfirmSaveChangesAsync().ConfigureAwait(true))
        {
            return;
        }

        IReadOnlyList<string> files = _dialogs.OpenFiles("編集する音声ファイルを開く", _decoder.DialogFilter, multiselect: false);
        if (files.Count == 0)
        {
            return;
        }

        await OpenFileAsync(files[0]).ConfigureAwait(true);
    }

    /// <summary>開いたり保存したりした音声ファイル（「最近使ったファイル」に記録する）</summary>
    public event EventHandler<string>? FileUsed;

    /// <summary>
    /// 「最近使ったファイル」から開く。処理中・変更を捨てないときは false。読み込みは裏で行い、読めなければ知らせる。
    /// </summary>
    public bool OpenRecentFile(string path) => BeginOpenFile(path);

    /// <summary>
    /// ほかのモードから送られたファイルを開き始める（保存していない編集があれば確認する）。
    /// 処理中・確認で取りやめたときは開かずに false。読み込みは後ろで続き、失敗はメッセージで知らせる。
    /// </summary>
    public bool BeginOpenFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (IsBusy)
        {
            return false;
        }

        // 保存していない編集があれば「保存する／保存しない／キャンセル」を聞く（ConfirmSaveChangesAsync と同じ聞き方）
        SaveChoice choice = UnsavedName is { } name
            ? _dialogs.AskSave("オーディオ編集", UnsavedChangesPrompt.SingleMessage(name))
            : SaveChoice.DontSave;
        switch (choice)
        {
            case SaveChoice.Save:
                _ = SaveThenOpenAsync(path);
                return true;
            case SaveChoice.DontSave:
                _ = OpenFileAsync(path);
                return true;
            default:
                return false;
        }
    }

    /// <summary>保存してから開く。保存を取りやめた・失敗したときは開かない。</summary>
    private async Task SaveThenOpenAsync(string path)
    {
        if (await SaveAsAsync().ConfigureAwait(true))
        {
            await OpenFileAsync(path).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// ドロップされたファイルを受け取る。最初の音声ファイル（フォルダは中の音声ファイル）を開く。
    /// 処理中なら何もせず、編集中の音があれば破棄してよいか確認する。音声ファイルがなければステータスバーで知らせる。
    /// </summary>
    public async Task DropFilesAsync(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Core.FileOpen.DroppedFileSet set = Core.FileOpen.DroppedFiles.Split(paths);
        if (set.Audio.Count == 0)
        {
            _status.Report(Core.FileOpen.DroppedFileSet.UnsupportedMessage(set));
            return;
        }

        if (IsBusy || !await ConfirmSaveChangesAsync().ConfigureAwait(true))
        {
            return;
        }

        await OpenFileAsync(set.Audio[0]).ConfigureAwait(true);
    }

    /// <summary>指定したファイルを開く（確認なし）。</summary>
    public async Task OpenFileAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (IsBusy)
        {
            return;
        }

        AudioClip? clip = await RunBusyAsync("読み込み中…", () => _decoder.Decode(path), $"「{Path.GetFileName(path)}」を開けませんでした").ConfigureAwait(true);
        if (clip is null)
        {
            return;
        }

        Stop();
        _filePath = path;
        _original = clip;
        SetClip(clip);
        History.Clear();
        OnPropertyChanged(nameof(FilePath));
        OnPropertyChanged(nameof(FileName));
        _status.Report(clip.IsTruncated
            ? $"{AudioClip.MaxSeconds / 60} 分を超えた部分は切りました：{FileName}"
            : $"開きました：{FileName}");
        FileUsed?.Invoke(this, path);
    }

    /// <summary>編集後の音を試聴する。</summary>
    public async Task PlayEditedAsync()
    {
        // 出力先のスピーカーを開いていなければ、メッセージを出して試聴しない（書き出しの計算もしない）
        if (_clip is null || IsBusy || !_ensureOutput())
        {
            return;
        }

        AudioClip? rendered = await RenderSelectedAsync().ConfigureAwait(true);
        if (rendered is not null)
        {
            StartPlayback(rendered, edited: true);
        }
    }

    /// <summary>編集前（確定済みの音）を試聴する。</summary>
    public void PlayOriginal()
    {
        if (_clip is not null && !IsBusy && _ensureOutput())
        {
            StartPlayback(_clip, edited: false);
        }
    }

    /// <summary>試聴を止める。</summary>
    public void Stop()
    {
        _player.Stop();
        IsPlaying = false;
    }

    /// <summary>表示中のページの編集を確定し、今の音にする。</summary>
    public async Task ApplyAsync()
    {
        if (_clip is null || IsBusy || !SelectedPage.HasPendingEdits)
        {
            return;
        }

        // 確定の前の状態（音と各ページの写し）を取っておく
        ClipSnapshot before = CaptureClipSnapshot();
        string title = SelectedPage.Title;
        AudioClip? rendered = await RenderSelectedAsync().ConfigureAwait(true);
        if (rendered is not null)
        {
            Stop();
            SetClip(rendered);
            RecordClipChange($"「{title}」の確定", before, rendered);
            _status.Report($"「{title}」の編集を確定しました");
        }
    }

    /// <summary>開いたときの音に戻す（確認あり）。</summary>
    public void Revert()
    {
        if (_original is null || IsBusy || !IsDirty)
        {
            return;
        }

        if (!_dialogs.Confirm("最初に戻す", "すべての編集を捨てて、開いたときの音に戻しますか？"))
        {
            return;
        }

        ClipSnapshot before = CaptureClipSnapshot();
        Stop();
        SetClip(_original);
        RecordClipChange("最初に戻す", before, _original);
        _status.Report("開いたときの音に戻しました");
    }

    /// <summary>編集後の音を WAV で保存する。保存した音を新しい基準にする。保存できたら true。</summary>
    public async Task<bool> SaveAsAsync()
    {
        if (_clip is null || IsBusy)
        {
            return false;
        }

        string defaultName = Path.GetFileNameWithoutExtension(_filePath!) + "_編集.wav";
        string? path = _dialogs.SaveFile("編集した音を保存", AudioClipIo.SaveFilter, defaultName);
        if (path is null)
        {
            return false;
        }

        Func<AudioClip, AudioClip> render = SelectedPage.CreateRenderer();
        AudioClip source = _clip;
        AudioClip? saved = await RunBusyAsync(
            "保存中…",
            () =>
            {
                AudioClip result = render(source);
                AudioClipIo.WriteWav(result, path);
                return result;
            },
            "保存できませんでした").ConfigureAwait(true);
        if (saved is null)
        {
            return false;
        }

        Stop();
        _filePath = path;
        _original = saved;
        SetClip(saved);
        History.Clear();   // 保存した音が新しい基準になる（保存の前には戻せない）
        OnPropertyChanged(nameof(FilePath));
        OnPropertyChanged(nameof(FileName));
        _status.Report($"保存しました：{FileName}");
        FileUsed?.Invoke(this, path);
        return true;
    }

    /// <summary>再生位置を動かす（0～1）。試聴中ならその位置から鳴らし直す。</summary>
    public void Seek(double ratio)
    {
        if (_clip is null)
        {
            return;
        }

        // 試聴中は鳴らしている音（編集後のこともある）の中で動かす
        AudioClip target = IsPlaying ? _player.Clip! : _clip;

        _startFrame = (int)(Math.Clamp(ratio, 0, 1) * target.FrameCount);
        if (IsPlaying)
        {
            _player.Play(target, _startFrame);
        }

        UpdatePosition(_startFrame, target);
    }

    /// <summary>再生位置の表示を更新する（画面のタイマーから定期的に呼ぶ）。</summary>
    public void RefreshPosition()
    {
        if (!IsPlaying)
        {
            return;
        }

        // 試聴中は必ず再生器に音がある
        UpdatePosition(_player.PositionFrame, _player.Clip!);
        if (!_player.IsPlaying)
        {
            // 最後まで鳴った
            IsPlaying = false;
            _startFrame = 0;
        }
    }

    /// <summary>キー入力（Space：編集後の試聴／停止）。処理したら true。</summary>
    public bool HandleKey(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Key != "Space" || !key.IsDown || key.IsRepeat || key.Ctrl || key.Alt || key.Shift)
        {
            return false;
        }

        if (IsPlaying)
        {
            Stop();
        }
        else
        {
            _ = PlayEditedAsync();
        }

        return true;
    }

    /// <summary>保存していない編集の名前（開いているファイル名）。編集がなければ null（終了時のまとめての確認に使う）。</summary>
    public string? UnsavedName => IsDirty ? Path.GetFileName(_filePath) : null;

    /// <summary>
    /// 続けてよいか（終了・開くの前）。保存していない編集があれば「保存する／保存しない／キャンセル」を聞く。
    /// 「保存する」で保存できた、または「保存しない」なら true。キャンセル・保存を取りやめた・失敗したら false。
    /// </summary>
    public async Task<bool> ConfirmSaveChangesAsync()
    {
        if (UnsavedName is not { } name)
        {
            return true;
        }

        return _dialogs.AskSave("オーディオ編集", UnsavedChangesPrompt.SingleMessage(name)) switch
        {
            SaveChoice.Save => await SaveAsAsync().ConfigureAwait(true),
            SaveChoice.DontSave => true,
            _ => false,
        };
    }

    private static string FormatTime(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 100}");
    }

    private RelayCommand Command(Action execute, Func<bool> canExecute)
    {
        var command = new RelayCommand(execute, canExecute);
        _commands.Add(command);
        return command;
    }

    private void RaiseCommands()
    {
        foreach (RelayCommand command in _commands)
        {
            command.RaiseCanExecuteChanged();
        }
    }

    private void SetClip(AudioClip clip) => SetClip(clip, null);

    /// <summary>音を入れ替える。<paramref name="pageSnapshots"/> があるページはその写しに戻し、ないページは読み込み直す。</summary>
    private void SetClip(AudioClip clip, IReadOnlyDictionary<IUndoableEditPage, object>? pageSnapshots)
    {
        _clip = clip;
        _startFrame = 0;
        Peaks = clip.ComputePeaks(PeakCount);
        foreach (IAudioEditPage page in Pages)
        {
            if (page is IUndoableEditPage undoable && pageSnapshots is not null && pageSnapshots.TryGetValue(undoable, out object? snapshot))
            {
                undoable.RestoreSnapshot(snapshot);
            }
            else
            {
                page.Load(clip);
            }
        }

        UpdatePosition(0, clip);
        OnPropertyChanged(nameof(Clip));
        OnPropertyChanged(nameof(HasClip));
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(IsDirty));
        RaiseCommands();
    }

    private ClipSnapshot CaptureClipSnapshot() => new(
        _clip!,
        Pages.OfType<IUndoableEditPage>().ToDictionary(p => p, p => p.CaptureSnapshot()));

    /// <summary>
    /// 音を入れ替えた操作（確定・最初に戻す）を積む。音のデータは大きいため、それより前の履歴は消して
    /// 確定前の音を1つだけ持つ。元に戻すと、確定前の音と各ページの未確定の編集に戻る。
    /// </summary>
    private void RecordClipChange(string name, ClipSnapshot before, AudioClip after)
    {
        History.Clear();
        History.Record(new DelegateEditCommand(
            name,
            execute: () =>
            {
                Stop();
                SetClip(after);
            },
            undo: () =>
            {
                Stop();
                SetClip(before.Clip, before.Pages);
            }));
    }

    /// <summary>音を入れ替える前の状態（音と各ページの写し）</summary>
    private sealed record ClipSnapshot(AudioClip Clip, IReadOnlyDictionary<IUndoableEditPage, object> Pages);

    private void StartPlayback(AudioClip clip, bool edited)
    {
        // 編集前後で長さが違うことがあるため、今の位置を割合で引き継ぐ
        AudioClip? previous = _player.Clip;
        int start = _startFrame;
        if (previous is not null && !ReferenceEquals(previous, clip) && previous.FrameCount > 0)
        {
            start = (int)((double)_startFrame / previous.FrameCount * clip.FrameCount);
        }

        if (start >= clip.FrameCount)
        {
            start = 0;
        }

        _player.Play(clip, start);
        _startFrame = start;
        _playingEdited = edited;
        IsPlaying = _player.IsPlaying;
        UpdatePosition(start, clip);
        OnPropertyChanged(nameof(IsPlayingEdited));
    }

    /// <summary>今鳴っているのが編集後の音か（画面の表示用）</summary>
    public bool IsPlayingEdited => _playingEdited;

    private void UpdatePosition(int frame, AudioClip clip)
    {
        Progress = clip.FrameCount == 0 ? 0 : (double)frame / clip.FrameCount;
        PositionText = FormatTime((double)frame / AudioClip.SampleRate);
    }

    private async Task<AudioClip?> RenderSelectedAsync()
    {
        AudioClip source = _clip!;
        if (!SelectedPage.HasPendingEdits)
        {
            return source;
        }

        Func<AudioClip, AudioClip> render = SelectedPage.CreateRenderer();
        return await RunBusyAsync("編集を計算中…", () => render(source), "編集した音を作れませんでした").ConfigureAwait(true);
    }

    private async Task<AudioClip?> RunBusyAsync(string message, Func<AudioClip> work, string errorMessage)
    {
        BusyMessage = message;
        IsBusy = true;

        // 計算の間は元に戻す・やり直しを止める（まとめている間の履歴は Undo/Redo が false を返す）
        using IDisposable pause = History.BeginGroup(message);
        try
        {
            return await _runInBackground(work).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.Error(errorMessage, ex);
            _dialogs.ShowError("オーディオ編集", $"{errorMessage}。\n{ex.Message}");
            return null;
        }
        finally
        {
            IsBusy = false;
            BusyMessage = string.Empty;
        }
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IAudioEditPage.HasPendingEdits))
        {
            OnPropertyChanged(nameof(IsDirty));
            RaiseCommands();
        }
    }
}
