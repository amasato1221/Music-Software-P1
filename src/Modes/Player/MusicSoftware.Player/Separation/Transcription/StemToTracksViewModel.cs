using System.Collections.ObjectModel;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>音符を揃えるグリッドの選択肢。</summary>
/// <param name="Name">画面に出す名前</param>
/// <param name="Beats">拍数（0 は揃えない）</param>
public sealed record GridOption(string Name, double Beats)
{
    /// <summary>選択肢（なし・8分・16分・32分）</summary>
    public static IReadOnlyList<GridOption> All { get; } =
    [
        new("揃えない", 0),
        new("8分音符", 0.5),
        new("16分音符", 0.25),
        new("32分音符", 0.125),
    ];

    /// <summary>既定（16分音符）</summary>
    public static GridOption Default => All[2];
}

/// <summary>パート1つ分の変換の選択。</summary>
public sealed class StemTrackRowViewModel : ObservableObject
{
    private bool _isSelected = true;
    private IStemTrackConverter? _selectedConverter;

    /// <summary>作成する。</summary>
    public StemTrackRowViewModel(StemKind kind, string path, IReadOnlyList<IStemTrackConverter> options, IStemTrackConverter? selected)
    {
        Kind = kind;
        Path = path ?? throw new ArgumentNullException(nameof(path));
        Options = options ?? throw new ArgumentNullException(nameof(options));
        _selectedConverter = selected is not null && options.Contains(selected) ? selected : options.FirstOrDefault();
        _isSelected = _selectedConverter is not null;
    }

    /// <summary>パート</summary>
    public StemKind Kind { get; }

    /// <summary>パートの名前</summary>
    public string Name => StemKinds.DisplayName(Kind);

    /// <summary>分離した WAV</summary>
    public string Path { get; }

    /// <summary>選べる変換の方法</summary>
    public IReadOnlyList<IStemTrackConverter> Options { get; }

    /// <summary>変換するか（選べる方法がなければ常に false）</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value && _selectedConverter is not null);
    }

    /// <summary>変換の方法</summary>
    public IStemTrackConverter? SelectedConverter
    {
        get => _selectedConverter;
        set
        {
            if (value is not null && Options.Contains(value))
            {
                SetProperty(ref _selectedConverter, value);
            }
        }
    }
}

/// <summary>
/// 分離したパートをシーケンサーのトラック（MIDI ノート・音声）に変える画面の状態。
/// 変える方法は <see cref="StemTrackConverterRegistry"/> に登録したものから、受け取り先（シーケンサー）が受け取れる種類だけを出す。
/// </summary>
public sealed class StemToTracksViewModel : ObservableObject, IDisposable
{
    /// <summary>ダイアログの題名</summary>
    public const string DialogTitle = "トラックに変換";

    /// <summary>MIDI ファイルの種類</summary>
    public const string MidiFilter = "標準 MIDI ファイル (*.mid)|*.mid";

    /// <summary>テンポの推定に使うサンプリング周波数</summary>
    public const int TempoSampleRate = 22050;

    private readonly ModeContext _context;
    private readonly StemTrackConversionOptions _options;
    private readonly Dictionary<(StemConversionRequest Request, string ConverterId), ImportedTrack> _cache = new();
    private readonly Dictionary<string, double> _levels = new();
    private CancellationTokenSource? _cancel;
    private double _tempo = TempoEstimator.DefaultTempo;
    private double _firstBeatSeconds;
    private bool _includeOriginal;
    private GridOption _grid;
    private bool _isBusy;
    private double _progressPercent;
    private string _statusText = string.Empty;

    /// <summary>作成する。</summary>
    /// <param name="context">共通サービス（ダイアログ・ステータス・モードの切替・トラックの受け取り先）</param>
    /// <param name="options">部品と、分離した結果</param>
    public StemToTracksViewModel(ModeContext context, StemTrackConversionOptions options)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _grid = GridOption.All.FirstOrDefault(g => g.Beats == options.Settings.TrackGridBeats) ?? GridOption.Default;

        ITrackImportSink sink = context.TrackImportSink;
        CanIncludeOriginal = sink.CanImport(TrackImportKind.Audio);
        _includeOriginal = CanIncludeOriginal && options.Settings.TrackIncludeOriginal;
        foreach ((StemKind kind, string path) in options.Stems)
        {
            IReadOnlyList<IStemTrackConverter> available = options.Registry.ForStem(kind, sink.CanImport);
            options.Settings.TrackConverters.TryGetValue(kind.ToString(), out string? savedId);
            IStemTrackConverter? saved = options.Registry.Find(savedId);
            Rows.Add(new StemTrackRowViewModel(kind, path, available, saved));
        }

        SendCommand = new RelayCommand(() => _ = SendToSequencerAsync(), () => !_isBusy);
        SaveMidiCommand = new RelayCommand(() => _ = SaveMidiAsync(), () => !_isBusy);
        EstimateTempoCommand = new RelayCommand(() => _ = EstimateTempoAsync(), () => !_isBusy && Rows.Count > 0);
        // 処理中（＝中止の仕組みがある）ときだけ押せる
        CancelCommand = new RelayCommand(() => _cancel!.Cancel(), () => _isBusy);
    }

    /// <summary>シーケンサーへ送れたので画面を閉じてよいとき</summary>
    public event EventHandler? CloseRequested;

    /// <summary>パートごとの選択</summary>
    public ObservableCollection<StemTrackRowViewModel> Rows { get; } = new();

    /// <summary>元の曲の名前（トラックの取り込みの名前・.mid の既定のファイル名）</summary>
    public string SongName => _options.SongName;

    /// <summary>テンポ（BPM、20～300）</summary>
    public double Tempo
    {
        get => _tempo;
        set
        {
            SetProperty(ref _tempo, Math.Clamp(Math.Round(value, 2), 20, 300));
            OnPropertyChanged();
        }
    }

    /// <summary>曲の頭からいちばん近い拍の頭の位置（秒、0 以上。グリッドをこの位置に合わせる）</summary>
    public double FirstBeatSeconds
    {
        get => _firstBeatSeconds;
        set
        {
            SetProperty(ref _firstBeatSeconds, Math.Max(0, Math.Round(value, 3)));
            OnPropertyChanged();
        }
    }

    /// <summary>曲の頭の前に足す拍数（すべてのトラックで同じ。曲の拍の頭が整数の拍になる）</summary>
    public double LeadInBeats => BeatGrid.LeadInBeats(Tempo, FirstBeatSeconds);

    /// <summary>元のパートを音声トラックで重ねられるか（受け取り先が音声トラックを受け取れるとき）</summary>
    public bool CanIncludeOriginal { get; }

    /// <summary>シーケンサーへ送るとき、MIDI にしたパートの元の音も音声トラックで重ねるか（聞き比べ用）</summary>
    public bool IncludeOriginal
    {
        get => _includeOriginal;
        set => SetProperty(ref _includeOriginal, value && CanIncludeOriginal);
    }

    /// <summary>グリッドの選択肢</summary>
    public IReadOnlyList<GridOption> GridOptions => GridOption.All;

    /// <summary>音符を揃えるグリッド</summary>
    public GridOption Grid
    {
        get => _grid;
        set => SetProperty(ref _grid, value ?? GridOption.Default);
    }

    /// <summary>処理中か</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            SetProperty(ref _isBusy, value);
            SendCommand.RaiseCanExecuteChanged();
            SaveMidiCommand.RaiseCanExecuteChanged();
            EstimateTempoCommand.RaiseCanExecuteChanged();
            CancelCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>進み具合（0～100）</summary>
    public double ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    /// <summary>状態の説明</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>シーケンサーへ送る</summary>
    public RelayCommand SendCommand { get; }

    /// <summary>.mid に保存する</summary>
    public RelayCommand SaveMidiCommand { get; }

    /// <summary>テンポを推定する</summary>
    public RelayCommand EstimateTempoCommand { get; }

    /// <summary>中止する</summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>
    /// テンポを推定する（ドラムのパートがあればドラム、なければ最初のパートから）。推定できたら true。
    /// </summary>
    public async Task<bool> EstimateTempoAsync()
    {
        if (_isBusy || Rows.Count == 0)
        {
            return false;
        }

        StemTrackRowViewModel row = Rows.FirstOrDefault(r => r.Kind == StemKind.Drums) ?? Rows[0];
        CancellationToken token = Begin("テンポと拍の位置を推定しています…");
        BeatGrid? grid = null;
        try
        {
            await _options.RunInBackground(() =>
            {
                float[] audio = _options.Services.ReadMono(row.Path, TempoSampleRate, token);
                var detector = new OnsetDetector(TempoSampleRate);
                float[] energy = detector.BandEnergies(audio, [(30, 11000)], token)[0];
                float[] rise = OnsetDetector.Rise(energy);
                double rough = TempoEstimator.Estimate(rise, detector.FrameSeconds);
                grid = BeatGridEstimator.Fit(rise, detector.FrameSeconds, detector.FrameToSeconds(0), rough, token);
            }).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            End("テンポの推定を中止しました。");
            return false;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or FormatException)
        {
            _context.Logger.Error("テンポを推定できませんでした", ex);
            End("テンポを推定できませんでした。");
            return false;
        }

        Tempo = grid!.Tempo;
        FirstBeatSeconds = grid.FirstBeatSeconds;
        End($"テンポを {Tempo:0.##}、最初の拍を {FirstBeatSeconds:0.###} 秒と推定しました（違っていたら直してください）。");
        return true;
    }

    /// <summary>
    /// 選んだパートを変換してシーケンサーへ送る（新しいトラックとして追加する）。送れたらシーケンサーのタブを開いて true。
    /// </summary>
    public async Task<bool> SendToSequencerAsync()
    {
        List<StemTrackRowViewModel> rows = SelectedRows();
        if (rows.Count == 0 || !EnsureRuntime(rows))
        {
            return false;
        }

        IReadOnlyList<ImportedTrack>? tracks = await ConvertAsync(rows).ConfigureAwait(true);
        if (tracks is null)
        {
            return false;
        }

        if (IncludeOriginal)
        {
            // 聞き比べ用に、MIDI にしたパートの元の音も同じ位置に重ねる
            tracks = tracks
                .Concat(rows
                    .Where(r => r.SelectedConverter!.OutputKind == TrackImportKind.Notes)
                    .Select(r => new AudioTrackImport($"{r.Name}（原曲）", r.Path, LeadInBeats)))
                .ToList();
        }

        TrackImportResult result = _context.TrackImportSink.Import(new TrackImportRequest(SongName, Tempo, tracks));
        StatusText = result.Message;
        if (!result.Succeeded)
        {
            _context.Dialogs.ShowError(DialogTitle, result.Message);
            return false;
        }

        SaveChoices();
        _context.Navigator.SwitchTo(ModeIds.Sequencer);
        CloseRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// 選んだパートのうち MIDI ノートになるものを変換して、標準 MIDI ファイルに保存する。保存できたら true。
    /// </summary>
    public async Task<bool> SaveMidiAsync()
    {
        List<StemTrackRowViewModel> rows = SelectedRows().Where(r => r.SelectedConverter!.OutputKind == TrackImportKind.Notes).ToList();
        if (rows.Count == 0)
        {
            if (!_isBusy)
            {
                StatusText = "MIDI にするパートがありません（「音声のまま」は MIDI に保存できません）。";
            }

            return false;
        }

        if (!EnsureRuntime(rows))
        {
            return false;
        }

        string? path = _context.Dialogs.SaveFile("MIDI ファイルに保存", MidiFilter, SongName + ".mid");
        if (path is null)
        {
            return false;
        }

        IReadOnlyList<ImportedTrack>? tracks = await ConvertAsync(rows).ConfigureAwait(true);
        if (tracks is null)
        {
            return false;
        }

        try
        {
            using Stream stream = _options.OpenWrite(path);
            StandardMidiWriter.Write(stream, Tempo, tracks.OfType<NoteTrackImport>().ToList());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Error("MIDI ファイルを保存できませんでした", ex);
            StatusText = "保存できませんでした。";
            _context.Dialogs.ShowError(DialogTitle, "MIDI ファイルを保存できませんでした。\n" + ex.Message);
            return false;
        }

        SaveChoices();
        StatusText = $"MIDI ファイルに保存しました：{Path.GetFileName(path)}";
        _context.Status.Report(StatusText);
        return true;
    }

    /// <summary>選んだ方法とグリッドを設定に残す（次に開いたときに使う）。</summary>
    public void SaveChoices()
    {
        _options.Settings.TrackGridBeats = Grid.Beats;
        _options.Settings.TrackIncludeOriginal = IncludeOriginal;
        foreach (StemTrackRowViewModel row in Rows.Where(r => r.SelectedConverter is not null))
        {
            _options.Settings.TrackConverters[row.Kind.ToString()] = row.SelectedConverter!.Id;
        }

        _options.SaveSettings();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = null;
    }

    // ───────────── 内部 ─────────────

    /// <summary>変換するパート。処理中・選んでいないときは知らせて空を返す。</summary>
    private List<StemTrackRowViewModel> SelectedRows()
    {
        if (_isBusy)
        {
            return [];
        }

        List<StemTrackRowViewModel> rows = Rows.Where(r => r.IsSelected && r.SelectedConverter is not null).ToList();
        if (rows.Count == 0)
        {
            StatusText = "変換するパートを選んでください。";
        }

        return rows;
    }

    /// <summary>AI を使う方法があれば、動かせるか確かめる（古い Visual C++ ランタイムで AI を読み込むと落ちるため）。</summary>
    private bool EnsureRuntime(IEnumerable<StemTrackRowViewModel> rows)
    {
        if (!rows.Any(r => r.SelectedConverter!.UsesAi) || _options.CheckRuntime() is not { } problem)
        {
            return true;
        }

        _context.Logger.Warn("採譜の AI を動かせません: " + problem);
        StatusText = "Visual C++ ランタイムの更新が必要です。";
        _context.Dialogs.ShowError(DialogTitle, problem);
        return false;
    }

    /// <summary>順に変換する（同じ条件で一度変換したものは使い回す）。失敗・中止なら知らせて null。</summary>
    private async Task<IReadOnlyList<ImportedTrack>?> ConvertAsync(IReadOnlyList<StemTrackRowViewModel> rows)
    {
        double leadIn = LeadInBeats;
        var jobs = rows.Select(r => (Row: r, Converter: r.SelectedConverter!, Request: new StemConversionRequest(r.Kind, r.Path, Tempo, Grid.Beats, leadIn))).ToList();
        var results = new ImportedTrack[jobs.Count];
        var levels = new double[jobs.Count];
        CancellationToken token = Begin("変換しています…");
        try
        {
            await _options.RunInBackground(() =>
            {
                for (int i = 0; i < jobs.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    levels[i] = Level(jobs[i].Row.Path, token);
                    var key = (jobs[i].Request, jobs[i].Converter.Id);
                    if (TryGetCached(key, out ImportedTrack? cached))
                    {
                        results[i] = cached;
                        continue;
                    }

                    int index = i;
                    string name = jobs[i].Row.Name;
                    _context.Dispatcher.Post(() => StatusText = $"{name}を変換しています…（{index + 1}/{jobs.Count}）");
                    var progress = new ActionProgress(p => _context.Dispatcher.Post(() => ProgressPercent = (index + p) / jobs.Count * 100));
                    results[i] = jobs[i].Converter.Convert(jobs[i].Request, progress, token);
                    lock (_cache)
                    {
                        _cache[key] = results[i];
                    }
                }
            }).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            End("変換を中止しました。");
            return null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or FormatException)
        {
            _context.Logger.Error("パートをトラックに変換できませんでした", ex);
            End("変換できませんでした。");
            _context.Dialogs.ShowError(DialogTitle, "変換できませんでした。\n" + ex.Message);
            return null;
        }

        // 原曲のパートの大きさの比を、MIDI にしたトラックの音量にする
        IReadOnlyList<double?> volumes = TrackLevels.Volumes(levels, results.Select(r => r is NoteTrackImport).ToList());
        for (int i = 0; i < results.Length; i++)
        {
            if (results[i] is NoteTrackImport notes)
            {
                results[i] = notes with { Volume = volumes[i] };
            }
        }

        End("変換しました。");
        return results;
    }

    /// <summary>パートの大きさ（実効値。同じパートは一度だけ測る）</summary>
    private double Level(string path, CancellationToken token)
    {
        lock (_levels)
        {
            if (_levels.TryGetValue(path, out double cached))
            {
                return cached;
            }
        }

        double level = TrackLevels.Rms(_options.Services.ReadMono(path, TrackLevels.SampleRate, token));
        lock (_levels)
        {
            _levels[path] = level;
        }

        return level;
    }

    private bool TryGetCached((StemConversionRequest, string) key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ImportedTrack? track)
    {
        lock (_cache)
        {
            return _cache.TryGetValue(key, out track);
        }
    }

    private CancellationToken Begin(string status)
    {
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        ProgressPercent = 0;
        StatusText = status;
        IsBusy = true;
        return _cancel.Token;
    }

    private void End(string status)
    {
        IsBusy = false;
        ProgressPercent = 0;
        StatusText = status;
    }

    /// <summary>その場で呼ぶ IProgress</summary>
    private sealed class ActionProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}

/// <summary>変換の画面に渡す部品と、分離した結果。</summary>
public sealed class StemTrackConversionOptions
{
    /// <summary>分離したパート（パートと WAV の場所）</summary>
    public required IReadOnlyList<(StemKind Kind, string Path)> Stems { get; init; }

    /// <summary>元の曲の名前</summary>
    public required string SongName { get; init; }

    /// <summary>変える方法の一覧</summary>
    public required StemTrackConverterRegistry Registry { get; init; }

    /// <summary>採譜の部品（テンポの推定で WAV を読むのに使う）</summary>
    public required TranscriptionServices Services { get; init; }

    /// <summary>設定（選んだ方法とグリッドを残す）</summary>
    public required StemSeparationSettings Settings { get; init; }

    /// <summary>設定を保存する</summary>
    public Action SaveSettings { get; init; } = () => { };

    /// <summary>AI を動かす前の確認（問題があれば説明、なければ null）</summary>
    public Func<string?> CheckRuntime { get; init; } = () => null;

    /// <summary>裏のスレッドで処理を動かす</summary>
    public Func<Action, Task> RunInBackground { get; init; } = Task.Run;

    /// <summary>書き込み用に開く（上書き）</summary>
    public Func<string, Stream> OpenWrite { get; init; } = path => new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
}
