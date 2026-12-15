using System.Collections.ObjectModel;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Player.Separation.Slicing;

/// <summary>切り出すパートの選択肢。</summary>
/// <param name="Kind">パート</param>
/// <param name="Path">分離した WAV</param>
public sealed record SliceStemChoice(StemKind Kind, string Path)
{
    /// <summary>画面に出す名前</summary>
    public string Name => StemKinds.DisplayName(Kind);
}

/// <summary>波形の上でつかんでいる端。</summary>
public enum SliceEdge
{
    /// <summary>つかんでいない</summary>
    None,

    /// <summary>開始</summary>
    Start,

    /// <summary>終了</summary>
    End,
}

/// <summary>
/// 分離したパートから1音ずつ切り出してサンプラーへ送る画面の状態。
/// 「検出」で候補を見つけ、候補を選ぶと波形に前後を含めて出し、端をドラッグして範囲を直せる。
/// チェックした候補（パッドの数まで）を WAV に保存し、サンプラーの選択中のパッドから順に読み込ませる。
/// </summary>
public sealed class SampleSlicerViewModel : ObservableObject, IDisposable
{
    /// <summary>ダイアログの題名</summary>
    public const string DialogTitle = "音の切り出し";

    /// <summary>一度にサンプラーへ送れる数（パッドの数）</summary>
    public const int MaxChecked = 16;

    /// <summary>範囲の最短の長さ（秒）</summary>
    public const double MinRangeSeconds = 0.01;

    /// <summary>端をつかめる距離（画面の点）</summary>
    public const double HandleTolerance = 8;

    /// <summary>試聴の音の名前</summary>
    public const string PreviewSourceName = "音の切り出しの試聴";

    private readonly ModeContext _context;
    private readonly SampleSlicerOptions _options;
    private readonly List<SliceCandidateViewModel> _all = new();
    private CancellationTokenSource? _cancel;
    private IDisposable? _preview;
    private SliceStemChoice? _selectedStem;
    private SliceStemChoice? _detectedStem;
    private float[] _analysis = [];
    private double _sensitivity;
    private double _minGapMilliseconds;
    private double _maxLengthSeconds;
    private bool _groupSimilar = true;
    private SliceCandidateViewModel? _selectedCandidate;
    private double _viewStart;
    private double _viewEnd;
    private SliceEdge _dragging;
    private bool _isBusy;
    private string _statusText = string.Empty;

    /// <summary>作成する。</summary>
    /// <param name="context">共通サービス（ダイアログ・ステータス・モードの切替・音の出力・サンプラーへの送り先）</param>
    /// <param name="options">分離した結果と部品</param>
    public SampleSlicerViewModel(ModeContext context, SampleSlicerOptions options)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        Stems = options.Stems.Select(s => new SliceStemChoice(s.Kind, s.Path)).ToList();

        DetectCommand = new RelayCommand(() => _ = DetectAsync(), () => !_isBusy && _selectedStem is not null);
        PreviewCommand = new RelayCommand(Preview, () => !_isBusy && _selectedCandidate is not null);
        StopPreviewCommand = new RelayCommand(StopPreview);
        SendCommand = new RelayCommand(() => _ = SendToSamplerAsync(), () => !_isBusy && CheckedCount > 0);
        SaveCommand = new RelayCommand(() => _ = SaveAsync(), () => !_isBusy && CheckedCount > 0);
        ClearChecksCommand = new RelayCommand(ClearChecks, () => CheckedCount > 0);
        // 処理中（＝中止の仕組みがある）ときだけ押せる
        CancelCommand = new RelayCommand(() => _cancel!.Cancel(), () => _isBusy);
        SelectedStem = Stems.FirstOrDefault(s => s.Kind == StemKind.Drums) ?? Stems.FirstOrDefault();
    }

    /// <summary>サンプラーへ送れたので画面を閉じてよいとき</summary>
    public event EventHandler? CloseRequested;

    /// <summary>波形の表示が変わったとき（範囲・選択・ドラッグ）</summary>
    public event EventHandler? WaveformChanged;

    /// <summary>元の曲の名前</summary>
    public string SongName => _options.SongName;

    /// <summary>切り出せるパート</summary>
    public IReadOnlyList<SliceStemChoice> Stems { get; }

    /// <summary>切り出すパート（変えると見つけ方をそのパートの既定に戻し、候補を消す）</summary>
    public SliceStemChoice? SelectedStem
    {
        get => _selectedStem;
        set
        {
            if (_isBusy || value is null || value == _selectedStem)
            {
                OnPropertyChanged();
                return;
            }

            _selectedStem = value;
            OnPropertyChanged();
            SliceDetectionOptions defaults = SliceDetectionOptions.DefaultFor(value.Kind);
            Sensitivity = defaults.Sensitivity;
            MinGapMilliseconds = defaults.MinGapSeconds * 1000;
            MaxLengthSeconds = defaults.MaxLengthSeconds;
            ClearCandidates();
            DetectCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>感度（0～1）</summary>
    public double Sensitivity
    {
        get => _sensitivity;
        set => SetProperty(ref _sensitivity, Math.Clamp(Math.Round(value, 2), 0, 1));
    }

    /// <summary>音と音の最短の間隔（ミリ秒、20～1000）</summary>
    public double MinGapMilliseconds
    {
        get => _minGapMilliseconds;
        set => SetProperty(ref _minGapMilliseconds, Math.Clamp(Math.Round(value), SliceDetectionOptions.MinGapLower * 1000, SliceDetectionOptions.MinGapUpper * 1000));
    }

    /// <summary>1音の最大の長さ（秒、0.05～30）</summary>
    public double MaxLengthSeconds
    {
        get => _maxLengthSeconds;
        set => SetProperty(ref _maxLengthSeconds, Math.Clamp(Math.Round(value, 2), SliceDetectionOptions.MaxLengthLower, SliceDetectionOptions.MaxLengthUpper));
    }

    /// <summary>似た音をまとめる（同じ種類・同じ高さの音はいちばん強い1つだけを出す）。オンにすると隠れた候補のチェックは外す。</summary>
    public bool GroupSimilar
    {
        get => _groupSimilar;
        set
        {
            if (SetProperty(ref _groupSimilar, value))
            {
                RefreshVisible();
            }
        }
    }

    /// <summary>見つけた候補の数（まとめる前）</summary>
    public int TotalCount => _all.Count;

    /// <summary>一覧に出す候補</summary>
    public ObservableCollection<SliceCandidateViewModel> Candidates { get; } = new();

    /// <summary>選んでいる候補（波形に出し、試聴する）</summary>
    public SliceCandidateViewModel? SelectedCandidate
    {
        get => _selectedCandidate;
        set
        {
            if (SetProperty(ref _selectedCandidate, value))
            {
                FitView();
                PreviewCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>チェックした数</summary>
    public int CheckedCount => Candidates.Count(c => c.IsChecked);

    /// <summary>チェックした数の説明（例：「3 / 16 個を選択」）</summary>
    public string CheckedText => $"{CheckedCount} / {MaxChecked} 個を選択";

    /// <summary>波形に出す範囲の始まり（秒）</summary>
    public double ViewStartSeconds => _viewStart;

    /// <summary>波形に出す範囲の終わり（秒）</summary>
    public double ViewEndSeconds => _viewEnd;

    /// <summary>パートの長さ（秒。検出した後）</summary>
    public double DurationSeconds => (double)_analysis.Length / SliceDetector.SampleRate;

    /// <summary>処理中か</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            SetProperty(ref _isBusy, value);
            RaiseCommands();
        }
    }

    /// <summary>状態の説明</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>保存先のフォルダ</summary>
    public string OutputFolder => _options.OutputFolder;

    /// <summary>候補を見つける</summary>
    public RelayCommand DetectCommand { get; }

    /// <summary>選んでいる候補を試聴する</summary>
    public RelayCommand PreviewCommand { get; }

    /// <summary>試聴を止める</summary>
    public RelayCommand StopPreviewCommand { get; }

    /// <summary>チェックした候補を保存してサンプラーへ送る</summary>
    public RelayCommand SendCommand { get; }

    /// <summary>チェックした候補を WAV に保存するだけ</summary>
    public RelayCommand SaveCommand { get; }

    /// <summary>チェックをすべて外す</summary>
    public RelayCommand ClearChecksCommand { get; }

    /// <summary>中止する</summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>
    /// 選んだパートから候補を見つける。見つけられたら true（0 個でも true）。
    /// </summary>
    public async Task<bool> DetectAsync()
    {
        if (_isBusy || _selectedStem is null)
        {
            return false;
        }

        SliceStemChoice stem = _selectedStem;
        var detection = new SliceDetectionOptions(Sensitivity, MinGapMilliseconds / 1000, MaxLengthSeconds);
        CancellationToken token = Begin($"{stem.Name}の音を探しています…");
        float[] audio = [];
        IReadOnlyList<SliceCandidate> found = [];
        try
        {
            await _options.RunInBackground(() =>
            {
                audio = _options.ReadMono(stem.Path, token);
                found = SliceDetector.Detect(audio, SliceDetector.SampleRate, stem.Kind == StemKind.Drums, detection, token);
            }).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            End("音の検出を中止しました。");
            return false;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            _context.Logger.Error("切り出す音を検出できませんでした", ex);
            End("音を検出できませんでした。");
            _context.Dialogs.ShowError(DialogTitle, "パートの音を読めませんでした。\n" + ex.Message);
            return false;
        }

        ClearCandidates();
        _analysis = audio;
        _detectedStem = stem;
        for (int i = 0; i < found.Count; i++)
        {
            var candidate = new SliceCandidateViewModel(i + 1, found[i], CanCheck);
            candidate.PropertyChanged += OnCandidateChanged;
            _all.Add(candidate);
        }

        RefreshVisible();
        int check = 0;
        foreach (SliceCandidateViewModel candidate in Candidates.Take(_groupSimilar ? MaxChecked : 0))
        {
            candidate.IsChecked = true;
            check++;
        }

        SelectedCandidate = Candidates.FirstOrDefault();
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(DurationSeconds));
        End(found.Count == 0
            ? "音が見つかりませんでした。感度を上げるか、別のパートを選んでください。"
            : $"{found.Count} 個の音を見つけました（一覧に {Candidates.Count} 個、うち {check} 個を選択）。");
        return true;
    }

    /// <summary>
    /// 選んでいる候補の開始を変える（0 以上、終了より <see cref="MinRangeSeconds"/> 以上前、長さは最大 30 秒）。
    /// </summary>
    public void SetStart(double seconds)
    {
        if (_selectedCandidate is not { } c)
        {
            return;
        }

        double low = Math.Max(0, c.EndSeconds - SliceDetectionOptions.MaxLengthUpper);
        c.StartSeconds = Math.Clamp(seconds, low, c.EndSeconds - MinRangeSeconds);
        WaveformChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 選んでいる候補の終了を変える（パートの長さまで、開始より <see cref="MinRangeSeconds"/> 以上後、長さは最大 30 秒）。
    /// </summary>
    public void SetEnd(double seconds)
    {
        if (_selectedCandidate is not { } c)
        {
            return;
        }

        double high = Math.Min(DurationSeconds, c.StartSeconds + SliceDetectionOptions.MaxLengthUpper);
        c.EndSeconds = Math.Clamp(seconds, c.StartSeconds + MinRangeSeconds, Math.Max(high, c.StartSeconds + MinRangeSeconds));
        WaveformChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>秒を波形の横位置にする。</summary>
    public double XAt(double seconds, double width) =>
        _viewEnd <= _viewStart || width <= 0 ? 0 : (seconds - _viewStart) / (_viewEnd - _viewStart) * width;

    /// <summary>波形の横位置を秒にする（表示の範囲に収める）。</summary>
    public double SecondsAt(double x, double width) =>
        width <= 0 ? _viewStart : _viewStart + Math.Clamp(x / width, 0, 1) * (_viewEnd - _viewStart);

    /// <summary>
    /// 波形の上で押した。開始・終了の近く（<see cref="HandleTolerance"/> 以内）ならその端をつかむ（両方近ければ近い方）。
    /// </summary>
    /// <returns>つかんだ端</returns>
    public SliceEdge BeginDrag(double x, double width)
    {
        _dragging = SliceEdge.None;
        if (_selectedCandidate is not { } c || width <= 0)
        {
            return _dragging;
        }

        double toStart = Math.Abs(x - XAt(c.StartSeconds, width));
        double toEnd = Math.Abs(x - XAt(c.EndSeconds, width));
        if (toStart <= HandleTolerance && toStart <= toEnd)
        {
            _dragging = SliceEdge.Start;
        }
        else if (toEnd <= HandleTolerance)
        {
            _dragging = SliceEdge.End;
        }

        return _dragging;
    }

    /// <summary>つかんでいる端を動かす。</summary>
    public void DragTo(double x, double width)
    {
        if (_dragging == SliceEdge.Start)
        {
            SetStart(SecondsAt(x, width));
        }
        else if (_dragging == SliceEdge.End)
        {
            SetEnd(SecondsAt(x, width));
        }
    }

    /// <summary>離した。表示の範囲を直した範囲に合わせ直す（さらに外側へ動かせるように）。</summary>
    public void EndDrag()
    {
        if (_dragging == SliceEdge.None)
        {
            return;
        }

        _dragging = SliceEdge.None;
        FitView();
    }

    /// <summary>
    /// 表示の範囲の波形（区切りごとの最小・最大）。検出の前・幅が 0 のときは空。
    /// </summary>
    /// <param name="columns">区切りの数（画面の横の点の数）</param>
    public IReadOnlyList<(float Min, float Max)> GetWaveform(int columns)
    {
        if (columns <= 0 || _analysis.Length == 0 || _viewEnd <= _viewStart)
        {
            return [];
        }

        var result = new (float, float)[columns];
        double perColumn = (_viewEnd - _viewStart) * SliceDetector.SampleRate / columns;
        int first = (int)(_viewStart * SliceDetector.SampleRate);
        for (int col = 0; col < columns; col++)
        {
            int from = Math.Min(_analysis.Length, first + (int)(col * perColumn));
            int to = Math.Min(_analysis.Length, Math.Max(from + 1, first + (int)((col + 1) * perColumn)));
            float min = 0, max = 0;
            for (int i = from; i < to; i++)
            {
                min = Math.Min(min, _analysis[i]);
                max = Math.Max(max, _analysis[i]);
            }

            result[col] = (min, max);
        }

        return result;
    }

    /// <summary>選んでいる候補を（両端にフェードを付けて）試聴する。前の試聴は止める。</summary>
    public void Preview()
    {
        if (_selectedCandidate is not { } c || _detectedStem is null)
        {
            return;
        }

        StopPreview();
        try
        {
            SliceAudio audio = _options.ReadRegion(_detectedStem.Path, c.StartSeconds, c.EndSeconds).WithFades();
            _preview = _context.AudioOutput.AddSource(audio.ToProvider(), PreviewSourceName);
        }
        catch (Exception ex) when (IsFileError(ex) || ex is ArgumentException)
        {
            _context.Logger.Error("切り出した音を試聴できませんでした", ex);
            StatusText = "試聴できませんでした。" + ex.Message;
        }
    }

    /// <summary>試聴を止める。</summary>
    public void StopPreview()
    {
        _preview?.Dispose();
        _preview = null;
    }

    /// <summary>
    /// チェックした候補を WAV に保存し、サンプラーの選択中のパッドから順に読み込ませる。
    /// 送れたらサンプラーのタブを開いて true。サンプラーが使えないときは保存だけして false。
    /// </summary>
    public async Task<bool> SendToSamplerAsync()
    {
        IReadOnlyList<string>? paths = await WriteCheckedAsync().ConfigureAwait(true);
        if (paths is null)
        {
            return false;
        }

        if (!_context.SamplerImport.Import(paths))
        {
            StatusText = $"サンプラーが使えないため、{paths.Count} 個の WAV を保存するだけにしました。";
            _context.Dialogs.ShowError(DialogTitle, StatusText + "\n保存先：" + OutputFolder);
            return false;
        }

        StopPreview();
        _context.Status.Report($"{paths.Count} 個の音をサンプラーへ送りました");
        _context.Navigator.SwitchTo(SamplerImportProxy.SamplerModeId);
        CloseRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>チェックした候補を WAV に保存するだけ。保存できたら true。</summary>
    public async Task<bool> SaveAsync()
    {
        IReadOnlyList<string>? paths = await WriteCheckedAsync().ConfigureAwait(true);
        if (paths is null)
        {
            return false;
        }

        StatusText = $"{paths.Count} 個の WAV を保存しました：{OutputFolder}";
        _context.Status.Report(StatusText);
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        StopPreview();
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = null;
    }

    // ───────────── 内部 ─────────────

    /// <summary>チェックした候補を順に保存する。選んでいない・失敗・中止なら知らせて null。</summary>
    private async Task<IReadOnlyList<string>?> WriteCheckedAsync()
    {
        List<SliceCandidateViewModel> chosen = Candidates.Where(c => c.IsChecked).ToList();
        if (_isBusy || _detectedStem is null || chosen.Count == 0)
        {
            if (!_isBusy)
            {
                StatusText = "切り出す音にチェックを付けてください。";
            }

            return null;
        }

        SliceStemChoice stem = _detectedStem;
        var jobs = chosen.Select(c => (c.Number, c.Label, c.StartSeconds, c.EndSeconds)).ToList();
        var paths = new List<string>();
        CancellationToken token = Begin("WAV に保存しています…");
        try
        {
            await _options.RunInBackground(() =>
            {
                _options.CreateDirectory(OutputFolder);
                foreach ((int number, string label, double start, double end) in jobs)
                {
                    token.ThrowIfCancellationRequested();
                    SliceAudio audio = _options.ReadRegion(stem.Path, start, end).WithFades();
                    string path = UniquePath(SampleFileName(stem.Kind, number, label));
                    using (Stream stream = _options.OpenWrite(path))
                    {
                        audio.WriteWav(stream);
                    }

                    paths.Add(path);
                }
            }).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            End($"保存を中止しました（{paths.Count} 個は保存済み）。");
            return null;
        }
        catch (Exception ex) when (IsFileError(ex) || ex is ArgumentException)
        {
            _context.Logger.Error("切り出した音を保存できませんでした", ex);
            End("保存できませんでした。");
            _context.Dialogs.ShowError(DialogTitle, "切り出した音を保存できませんでした。\n" + ex.Message);
            return null;
        }

        End($"{paths.Count} 個の WAV を保存しました。");
        return paths;
    }

    /// <summary>保存するファイル名（例：「ドラム_03_キック.wav」。ファイル名に使えない文字は _ にする）</summary>
    public static string SampleFileName(StemKind kind, int number, string label)
    {
        string name = $"{StemKinds.DisplayName(kind)}_{number:00}_{label}.wav";
        foreach (char bad in "\\/:*?\"<>|")
        {
            name = name.Replace(bad, '_');
        }

        return name;
    }

    /// <summary>同じ名前のファイルがあれば「名前 (2).wav」のように番号を足す（前に保存したものを上書きしない）。</summary>
    private string UniquePath(string fileName)
    {
        string path = Path.Combine(OutputFolder, fileName);
        string stem = Path.GetFileNameWithoutExtension(fileName);
        for (int n = 2; _options.FileExists(path); n++)
        {
            path = Path.Combine(OutputFolder, $"{stem} ({n}).wav");
        }

        return path;
    }

    /// <summary>チェックを付けてよいか（外すのはいつでもよい。付けるのはパッドの数まで）</summary>
    private bool CanCheck(SliceCandidateViewModel candidate, bool value)
    {
        if (value && CheckedCount >= MaxChecked)
        {
            StatusText = $"サンプラーのパッドは {MaxChecked} 個なので、一度に選べるのは {MaxChecked} 個までです。";
            return false;
        }

        return true;
    }

    /// <summary>候補のチェックが変わったら、数の表示とボタンを直す。</summary>
    private void OnCandidateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SliceCandidateViewModel.IsChecked))
        {
            NotifyChecked();
        }
    }

    private void NotifyChecked()
    {
        OnPropertyChanged(nameof(CheckedCount));
        OnPropertyChanged(nameof(CheckedText));
        RaiseCommands();
    }

    private void ClearChecks()
    {
        foreach (SliceCandidateViewModel candidate in _all)
        {
            candidate.IsChecked = false;
        }
    }

    /// <summary>まとめるかどうかに合わせて一覧を作り直す（隠れた候補のチェックは外す）。</summary>
    private void RefreshVisible()
    {
        HashSet<SliceCandidate> shown = _groupSimilar
            ? SliceDetector.Representatives(_all.Select(c => c.Candidate)).ToHashSet()
            : _all.Select(c => c.Candidate).ToHashSet();
        SliceCandidateViewModel? selected = _selectedCandidate;
        Candidates.Clear();
        foreach (SliceCandidateViewModel candidate in _all)
        {
            if (shown.Contains(candidate.Candidate))
            {
                Candidates.Add(candidate);
            }
            else
            {
                candidate.IsChecked = false;
            }
        }

        SelectedCandidate = selected is not null && Candidates.Contains(selected) ? selected : Candidates.FirstOrDefault();
        NotifyChecked();
    }

    private void ClearCandidates()
    {
        StopPreview();
        foreach (SliceCandidateViewModel candidate in _all)
        {
            candidate.PropertyChanged -= OnCandidateChanged;
        }

        _all.Clear();
        Candidates.Clear();
        _analysis = [];
        _detectedStem = null;
        SelectedCandidate = null;
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(DurationSeconds));
        NotifyChecked();
        FitView();
    }

    /// <summary>表示の範囲を、選んでいる候補の前後（長さの 1/4、最低 0.1 秒）に合わせる。</summary>
    private void FitView()
    {
        if (_selectedCandidate is { } c)
        {
            double pad = Math.Max(0.1, c.LengthSeconds / 4);
            _viewStart = Math.Max(0, c.StartSeconds - pad);
            _viewEnd = Math.Min(DurationSeconds, c.EndSeconds + pad);
        }
        else
        {
            _viewStart = 0;
            _viewEnd = 0;
        }

        OnPropertyChanged(nameof(ViewStartSeconds));
        OnPropertyChanged(nameof(ViewEndSeconds));
        WaveformChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or FormatException;

    private void RaiseCommands()
    {
        DetectCommand.RaiseCanExecuteChanged();
        PreviewCommand.RaiseCanExecuteChanged();
        SendCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
        ClearChecksCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
    }

    private CancellationToken Begin(string status)
    {
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        StatusText = status;
        IsBusy = true;
        return _cancel.Token;
    }

    private void End(string status)
    {
        IsBusy = false;
        StatusText = status;
    }
}

/// <summary>音の切り出しの画面に渡す、分離した結果と部品。</summary>
public sealed class SampleSlicerOptions
{
    /// <summary>分離したパート（パートと WAV の場所）</summary>
    public required IReadOnlyList<(StemKind Kind, string Path)> Stems { get; init; }

    /// <summary>元の曲の名前</summary>
    public required string SongName { get; init; }

    /// <summary>切り出した WAV の保存先（分離の結果のフォルダの「サンプル」）</summary>
    public required string OutputFolder { get; init; }

    /// <summary>分析用にモノラル・44.1kHz で読む</summary>
    public Func<string, CancellationToken, float[]> ReadMono { get; init; } = SliceAudio.ReadMono;

    /// <summary>WAV の一部を読む（パス・開始秒・終了秒）</summary>
    public Func<string, double, double, SliceAudio> ReadRegion { get; init; } = SliceAudio.Read;

    /// <summary>裏のスレッドで処理を動かす</summary>
    public Func<Action, Task> RunInBackground { get; init; } = Task.Run;

    /// <summary>書き込み用に開く（上書き）</summary>
    public Func<string, Stream> OpenWrite { get; init; } = path => new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);

    /// <summary>ファイルがあるか</summary>
    public Func<string, bool> FileExists { get; init; } = File.Exists;

    /// <summary>フォルダを作る</summary>
    public Action<string> CreateDirectory { get; init; } = path => Directory.CreateDirectory(path);
}
