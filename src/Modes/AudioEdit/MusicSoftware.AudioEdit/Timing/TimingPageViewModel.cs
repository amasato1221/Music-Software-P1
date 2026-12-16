using System.Globalization;
using System.Windows.Input;
using MusicSoftware.Audio.Analysis;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.AudioEdit.Timing;

/// <summary>音の解析結果（打点らしさとテンポ）。</summary>
/// <param name="Envelope">打点らしさの時間変化</param>
/// <param name="Tempo">テンポ</param>
public sealed record TimingAnalysis(OnsetEnvelope Envelope, TempoEstimate Tempo);

/// <summary>グリッドの選択肢</summary>
/// <param name="Division">細かさ</param>
/// <param name="Name">表示名</param>
public sealed record GridChoice(GridDivision Division, string Name);

/// <summary>
/// タイミングページの元に戻すための写し（音・解析結果・印・長さ・テンポ・最初の拍・感度）。
/// グリッド・強さ・合わせたいテンポは「次の操作の設定」なので含めない。
/// </summary>
internal sealed record TimingState(
    AudioClip? Clip,
    TimingAnalysis? Analysis,
    TimingMarker[] Markers,
    double LengthPercent,
    double Bpm,
    double FirstBeatSeconds,
    double Sensitivity)
{
    /// <inheritdoc />
    public bool Equals(TimingState? other) =>
        other is not null
        && ReferenceEquals(Clip, other.Clip)
        && ReferenceEquals(Analysis, other.Analysis)
        && Markers.AsSpan().SequenceEqual(other.Markers)
        && LengthPercent.Equals(other.LengthPercent)
        && Bpm.Equals(other.Bpm)
        && FirstBeatSeconds.Equals(other.FirstBeatSeconds)
        && Sensitivity.Equals(other.Sensitivity);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Markers.Length, LengthPercent, Bpm, FirstBeatSeconds, Sensitivity);
}

/// <summary>
/// ページ「タイミング」：テンポ検出（AT-01）、打点検出（AT-02）、1音ずつの移動（AT-03）、クオンタイズ（AT-04）、伸縮（AT-05）。
/// 印の位置は伸縮をかける前のフレームで持ち、音を作るときに全体の伸縮をかける。
/// </summary>
public sealed class TimingPageViewModel : ObservableObject, IUndoableEditPage
{
    /// <summary>テンポの下限</summary>
    public const double MinTempo = 20;

    /// <summary>テンポの上限</summary>
    public const double MaxTempo = 300;

    /// <summary>長さの下限（%）</summary>
    public const double MinLengthPercent = 50;

    /// <summary>長さの上限（%）</summary>
    public const double MaxLengthPercent = 200;

    /// <summary>新しく足す印と前後の印との最小の間隔（フレーム、20ms）</summary>
    public const int MinAddGapFrames = TimingMath.MinGapFrames * 2;

    /// <summary>表示範囲の最小の幅（フレーム、0.1 秒）</summary>
    public const int MinViewFrames = AudioClip.SampleRate / 10;

    private readonly Func<Func<TimingAnalysis>, Task<TimingAnalysis>> _runInBackground;
    private readonly IStatusReporter _status;
    private readonly List<RelayCommand> _commands = new();
    private readonly HashSet<int> _selected = new();
    private readonly PageUndoRecorder<TimingState> _undo;
    private AudioClip? _clip;
    private TimingAnalysis? _analysis;
    private TimingMarker[] _markers = Array.Empty<TimingMarker>();
    private bool _isAnalyzing;
    private double _sensitivity = 0.5;
    private double _bpm = TempoDetector.DefaultBpm;
    private double _firstBeatSeconds;
    private GridChoice _grid;
    private bool _triplet;
    private double _strengthPercent = 100;
    private double _lengthPercent = 100;
    private double _targetBpm = TempoDetector.DefaultBpm;
    private int _viewStart;
    private int _viewEnd;
    private int _version;

    /// <summary>作成する。</summary>
    /// <param name="status">ステータスバー</param>
    /// <param name="runInBackground">解析を計算用のスレッドで動かす（null なら Task.Run。テストでは同期で動かす）</param>
    public TimingPageViewModel(IStatusReporter status, Func<Func<TimingAnalysis>, Task<TimingAnalysis>>? runInBackground = null)
    {
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _runInBackground = runInBackground ?? (work => Task.Run(work));
        GridChoices = new[]
        {
            new GridChoice(GridDivision.Quarter, "1/4"),
            new GridChoice(GridDivision.Eighth, "1/8"),
            new GridChoice(GridDivision.Sixteenth, "1/16"),
            new GridChoice(GridDivision.ThirtySecond, "1/32"),
        };
        _grid = GridChoices[2];

        HalveTempoCommand = Command(() => Bpm /= 2, () => HasClip);
        DoubleTempoCommand = Command(() => Bpm *= 2, () => HasClip);
        RedetectCommand = Command(Redetect, () => _analysis is not null);
        QuantizeCommand = Command(Quantize, () => _markers.Length > 0);
        RemoveSelectedCommand = Command(RemoveSelected, () => _selected.Count > 0);
        ResetSelectedCommand = Command(ResetSelected, () => _selected.Count > 0);
        ResetAllCommand = Command(ResetAll, () => HasPendingEdits);
        MatchTempoCommand = Command(MatchTempo, () => HasClip);
        ShowAllCommand = Command(ShowAll, () => HasClip);
        _undo = new PageUndoRecorder<TimingState>(Capture, Restore);
    }

    /// <inheritdoc />
    public UndoHistory? History
    {
        get => _undo.History;
        set => _undo.History = value;
    }

    /// <inheritdoc />
    public string Title => AudioEditMode.TimingTitle;

    /// <inheritdoc />
    public bool HasPendingEdits => _markers.Any(m => m.IsMoved) || Math.Abs(_lengthPercent - 100) > 1e-9;

    /// <summary>編集する音（なければ null）</summary>
    public AudioClip? Clip => _clip;

    /// <summary>音があるか</summary>
    public bool HasClip => _clip is not null;

    /// <summary>解析中か</summary>
    public bool IsAnalyzing
    {
        get => _isAnalyzing;
        private set => SetProperty(ref _isAnalyzing, value);
    }

    /// <summary>打点の印（元の位置の小さい順）</summary>
    public IReadOnlyList<TimingMarker> Markers => _markers;

    /// <summary>選んでいる印の番号</summary>
    public IReadOnlyCollection<int> SelectedIndices => _selected;

    /// <summary>印の数と動かした数の表示</summary>
    public string MarkerSummary => string.Create(
        CultureInfo.InvariantCulture,
        $"打点 {_markers.Length} 個（動かした {_markers.Count(m => m.IsMoved)}・選択 {_selected.Count}）");

    /// <summary>検出したテンポの表示</summary>
    public string DetectedText => _analysis is null
        ? (IsAnalyzing ? "解析中…" : "－")
        : string.Create(CultureInfo.InvariantCulture, $"{_analysis.Tempo.Bpm:0.0} BPM（確からしさ {_analysis.Tempo.Confidence * 100:0}%）");

    /// <summary>感度（0～1）。変えると打点を検出し直す（動かした印は元に戻る）。</summary>
    public double Sensitivity
    {
        get => _sensitivity;
        set
        {
            if (SetProperty(ref _sensitivity, Math.Clamp(value, 0, 1)))
            {
                PickMarkers();
                _undo.Record("感度の変更", nameof(Sensitivity));
            }
        }
    }

    /// <summary>テンポ（20～300 BPM）。グリッドと「合わせる」の元になる。</summary>
    public double Bpm
    {
        get => _bpm;
        set
        {
            if (SetProperty(ref _bpm, Math.Clamp(value, MinTempo, MaxTempo)))
            {
                OnPropertyChanged(nameof(ResultBpm));
                OnPropertyChanged(nameof(Grid));
                _undo.Record("テンポの変更", nameof(Bpm));
            }
        }
    }

    /// <summary>最初の拍の位置（秒、0 以上）</summary>
    public double FirstBeatSeconds
    {
        get => _firstBeatSeconds;
        set
        {
            if (SetProperty(ref _firstBeatSeconds, Math.Max(0, value)))
            {
                OnPropertyChanged(nameof(Grid));
                _undo.Record("最初の拍の変更", nameof(FirstBeatSeconds));
            }
        }
    }

    /// <summary>今の拍のグリッド</summary>
    public BeatGrid Grid => new(_bpm, _firstBeatSeconds);

    /// <summary>グリッドの選択肢</summary>
    public IReadOnlyList<GridChoice> GridChoices { get; }

    /// <summary>選んでいるグリッド</summary>
    public GridChoice SelectedGrid
    {
        get => _grid;
        set
        {
            if (value is not null && SetProperty(ref _grid, value))
            {
                OnPropertyChanged(nameof(Grid));
            }
        }
    }

    /// <summary>3連符のグリッドにするか</summary>
    public bool Triplet
    {
        get => _triplet;
        set
        {
            if (SetProperty(ref _triplet, value))
            {
                OnPropertyChanged(nameof(Grid));
            }
        }
    }

    /// <summary>クオンタイズの強さ（0～100%）</summary>
    public double StrengthPercent
    {
        get => _strengthPercent;
        set => SetProperty(ref _strengthPercent, Math.Clamp(value, 0, 100));
    }

    /// <summary>全体の長さ（50～200%）</summary>
    public double LengthPercent
    {
        get => _lengthPercent;
        set
        {
            if (SetProperty(ref _lengthPercent, Math.Clamp(value, MinLengthPercent, MaxLengthPercent)))
            {
                OnPropertyChanged(nameof(ResultBpm));
                OnEditsChanged();
                _undo.Record("長さの変更", nameof(LengthPercent));
            }
        }
    }

    /// <summary>合わせたいテンポ（20～300 BPM、例：シーケンサーの曲のテンポ）</summary>
    public double TargetBpm
    {
        get => _targetBpm;
        set => SetProperty(ref _targetBpm, Math.Clamp(value, MinTempo, MaxTempo));
    }

    /// <summary>伸縮した後のテンポ</summary>
    public double ResultBpm => _bpm * 100 / _lengthPercent;

    /// <summary>表示範囲の始まり（フレーム）</summary>
    public int ViewStart => _viewStart;

    /// <summary>表示範囲の終わり（フレーム、含まない）</summary>
    public int ViewEnd => _viewEnd;

    /// <summary>テンポを半分にする</summary>
    public ICommand HalveTempoCommand { get; }

    /// <summary>テンポを倍にする</summary>
    public ICommand DoubleTempoCommand { get; }

    /// <summary>検出したテンポ・最初の拍に戻す</summary>
    public ICommand RedetectCommand { get; }

    /// <summary>クオンタイズする（選んだ印、なければ全部）</summary>
    public ICommand QuantizeCommand { get; }

    /// <summary>選んだ印を消す</summary>
    public ICommand RemoveSelectedCommand { get; }

    /// <summary>選んだ印を元の位置に戻す</summary>
    public ICommand ResetSelectedCommand { get; }

    /// <summary>印の移動と伸縮をすべて元に戻す</summary>
    public ICommand ResetAllCommand { get; }

    /// <summary>合わせたいテンポになるよう長さを変える</summary>
    public ICommand MatchTempoCommand { get; }

    /// <summary>全体を表示する</summary>
    public ICommand ShowAllCommand { get; }

    /// <summary>解析が終わるのを待つ（テスト・画面の確認用）。</summary>
    internal Task? AnalysisTask { get; private set; }

    /// <inheritdoc />
    public void Load(AudioClip? clip)
    {
        _version++;
        _clip = clip;
        _analysis = null;
        _markers = Array.Empty<TimingMarker>();
        _selected.Clear();
        _lengthPercent = 100;
        _viewStart = 0;
        _viewEnd = clip?.FrameCount ?? 0;
        RaiseAll();
        _undo.Reset();
        AnalysisTask = clip is null ? null : AnalyzeAsync(clip, _version);
    }

    /// <inheritdoc />
    public object CaptureSnapshot() => Capture();

    /// <inheritdoc />
    public void RestoreSnapshot(object snapshot)
    {
        if (snapshot is TimingState state)
        {
            Restore(state);
            _undo.Reset();
        }
    }

    /// <summary>印のドラッグを始める（離すまで履歴に積まない）。</summary>
    public void BeginMarkerDrag() => _undo.BeginGesture();

    /// <summary>印のドラッグを終える（動かしていれば「打点の移動」を1手として積む）。</summary>
    public void EndMarkerDrag() => _undo.EndGesture("打点の移動");

    /// <inheritdoc />
    public Func<AudioClip, AudioClip> CreateRenderer()
    {
        // 今の印と倍率の写しを取る（計算用のスレッドではページに触れない）
        TimingMarker[] markers = _markers.ToArray();
        double ratio = _lengthPercent / 100;
        return clip => WsolaStretcher.Render(clip, TimingMath.BuildMap(markers, Math.Max(1, clip.FrameCount), ratio));
    }

    /// <summary>印を選ぶ。<paramref name="additive"/> なら今の選択に足す（選んでいれば外す）。</summary>
    public void SelectMarker(int index, bool additive)
    {
        if (index < 0 || index >= _markers.Length)
        {
            return;
        }

        if (!additive)
        {
            _selected.Clear();
            _selected.Add(index);
        }
        else if (!_selected.Remove(index))
        {
            _selected.Add(index);
        }

        OnSelectionChanged();
    }

    /// <summary>選択を外す。</summary>
    public void ClearSelection()
    {
        if (_selected.Count > 0)
        {
            _selected.Clear();
            OnSelectionChanged();
        }
    }

    /// <summary>印を動かす（前後の印とぶつからない範囲に収める）。</summary>
    /// <returns>動かした後の位置。印がなければ -1</returns>
    public int MoveMarker(int index, int targetFrame)
    {
        if (_clip is null || index < 0 || index >= _markers.Length)
        {
            return -1;
        }

        int target = TimingMath.ClampTarget(_markers, index, targetFrame, _clip.FrameCount);
        if (target != _markers[index].TargetFrame)
        {
            _markers[index] = _markers[index] with { TargetFrame = target };
            OnMarkersChanged();
            _undo.Record("打点の移動");
        }

        return target;
    }

    /// <summary>選んだ印を少しずつ動かす（ミリ秒、マイナスは前へ）。</summary>
    public void NudgeSelected(double milliseconds)
    {
        // 前へ動かすときは前の印から、後ろへ動かすときは後ろの印から順に動かす（ぶつからないように）
        IEnumerable<int> order = milliseconds < 0 ? _selected.OrderBy(i => i) : _selected.OrderByDescending(i => i);
        int delta = (int)Math.Round(milliseconds * AudioClip.SampleRate / 1000);
        using (_undo.Suspend())
        {
            foreach (int i in order.ToArray())
            {
                MoveMarker(i, _markers[i].TargetFrame + delta);
            }
        }

        // 矢印キーを続けて押したときは1手にまとめる
        _undo.Record("打点を少し動かす", nameof(NudgeSelected));
    }

    /// <summary>印を足す（その位置で動かしていない印）。前後の印に近すぎるときは足さない。</summary>
    /// <returns>足した印の番号。足さなかったら -1</returns>
    public int AddMarker(int sourceFrame)
    {
        if (_clip is null || sourceFrame < MinAddGapFrames || sourceFrame > _clip.FrameCount - MinAddGapFrames)
        {
            return -1;
        }

        // 元の位置の順に入れる場所
        int index = 0;
        while (index < _markers.Length && _markers[index].SourceFrame < sourceFrame)
        {
            index++;
        }

        // 前後の印（元の位置・動かした先とも）から十分離れているか
        bool farFromPrevious = index == 0 || (sourceFrame - _markers[index - 1].SourceFrame >= MinAddGapFrames && sourceFrame - _markers[index - 1].TargetFrame >= MinAddGapFrames);
        bool farFromNext = index == _markers.Length || (_markers[index].SourceFrame - sourceFrame >= MinAddGapFrames && _markers[index].TargetFrame - sourceFrame >= MinAddGapFrames);
        if (!farFromPrevious || !farFromNext)
        {
            _status.Report("近くに印があるため足せません");
            return -1;
        }

        var list = _markers.ToList();
        list.Insert(index, new TimingMarker(sourceFrame, sourceFrame));
        _markers = list.ToArray();

        // 後ろの印の選択の番号を1つずらす
        int[] shifted = _selected.Select(i => i >= index ? i + 1 : i).ToArray();
        _selected.Clear();
        _selected.UnionWith(shifted);
        _selected.Add(index);
        OnMarkersChanged();
        OnSelectionChanged();
        _undo.Record("打点の追加");
        return index;
    }

    /// <summary>表示範囲を拡大・縮小する（<paramref name="factor"/> が 1 より小さいと拡大）。</summary>
    /// <param name="centerFrame">中心にする位置</param>
    /// <param name="factor">幅の倍率</param>
    public void Zoom(int centerFrame, double factor)
    {
        if (_clip is null || _clip.FrameCount == 0 || factor <= 0)
        {
            return;
        }

        // 表示範囲は音があれば幅 1 以上（全体か、拡大した範囲）
        int total = _clip.FrameCount;
        double width = Math.Clamp((_viewEnd - _viewStart) * factor, Math.Min(MinViewFrames, total), total);
        double ratio = (double)(centerFrame - _viewStart) / (_viewEnd - _viewStart);
        double start = centerFrame - width * Math.Clamp(ratio, 0, 1);
        SetView(start, width);
    }

    /// <summary>表示範囲を動かす（フレーム、マイナスは前へ）。</summary>
    public void Pan(int deltaFrames)
    {
        if (_clip is { FrameCount: > 0 })
        {
            SetView(_viewStart + (double)deltaFrames, _viewEnd - _viewStart);
        }
    }

    private RelayCommand Command(Action execute, Func<bool> canExecute)
    {
        var command = new RelayCommand(execute, canExecute);
        _commands.Add(command);
        return command;
    }

    private async Task AnalyzeAsync(AudioClip clip, int version)
    {
        IsAnalyzing = true;
        OnPropertyChanged(nameof(DetectedText));
        try
        {
            TimingAnalysis analysis = await _runInBackground(() =>
            {
                OnsetEnvelope envelope = OnsetEnvelope.Compute(clip.ToMono(), AudioClip.SampleRate);
                return new TimingAnalysis(envelope, TempoDetector.Detect(envelope));
            }).ConfigureAwait(true);

            // 解析の間に別の音になっていたら捨てる
            if (version != _version)
            {
                return;
            }

            _analysis = analysis;
            _bpm = Math.Clamp(analysis.Tempo.Bpm, MinTempo, MaxTempo);
            _firstBeatSeconds = analysis.Tempo.FirstBeatSeconds;
            _targetBpm = _bpm;
            PickMarkers();
            _undo.Reset();   // 解析の結果は操作ではないので積まない（ここが元に戻せる最初の状態）
            _status.Report(string.Create(CultureInfo.InvariantCulture, $"テンポ {_bpm:0.0} BPM、打点 {_markers.Length} 個を検出しました"));
        }
        catch (Exception ex)
        {
            _status.ReportError(FailureExplainer.Short("タイミングを解析できませんでした", ex), FailureExplainer.TechnicalDetail(ex));
        }
        finally
        {
            // 解析の間に別の音・写しへ切り替わっていたら、その解析中の表示は消さない
            if (version == _version)
            {
                IsAnalyzing = false;
                RaiseAll();
            }
        }
    }

    private void PickMarkers()
    {
        if (_analysis is null)
        {
            return;
        }

        _markers = _analysis.Envelope.PickOnsets(_sensitivity)
            .Where(f => f > 0)
            .Select(f => new TimingMarker(f, f))
            .ToArray();
        _selected.Clear();
        OnMarkersChanged();
        OnSelectionChanged();
    }

    private void Redetect()
    {
        using (_undo.Suspend())
        {
            Bpm = _analysis!.Tempo.Bpm;
            FirstBeatSeconds = _analysis.Tempo.FirstBeatSeconds;
        }

        _undo.Record("検出したテンポに戻す");
    }

    private void Quantize()
    {
        Func<int, bool>? isTarget = _selected.Count > 0 ? _selected.Contains : null;
        _markers = TimingMath.Quantize(
            _markers,
            Grid,
            _grid.Division,
            _triplet,
            _strengthPercent / 100,
            isTarget,
            _clip!.FrameCount,
            AudioClip.SampleRate);
        OnMarkersChanged();
        _undo.Record("クオンタイズ");
        _status.Report(isTarget is null ? "全部の打点をクオンタイズしました" : "選んだ打点をクオンタイズしました");
    }

    private void RemoveSelected()
    {
        _markers = _markers.Where((_, i) => !_selected.Contains(i)).ToArray();
        _selected.Clear();
        OnMarkersChanged();
        OnSelectionChanged();
        _undo.Record("打点の削除");
    }

    private void ResetSelected()
    {
        foreach (int i in _selected)
        {
            _markers[i] = _markers[i] with { TargetFrame = _markers[i].SourceFrame };
        }

        OnMarkersChanged();
        _undo.Record("選んだ打点を元の位置に");
    }

    private void ResetAll()
    {
        _markers = _markers.Select(m => m with { TargetFrame = m.SourceFrame }).ToArray();
        _lengthPercent = 100;
        OnPropertyChanged(nameof(LengthPercent));
        OnPropertyChanged(nameof(ResultBpm));
        OnMarkersChanged();
        _undo.Record("タイミングをすべて元に戻す");
    }

    private void MatchTempo()
    {
        double percent = _bpm / _targetBpm * 100;
        LengthPercent = percent;
        if (percent < MinLengthPercent || percent > MaxLengthPercent)
        {
            _status.Report($"長さは {MinLengthPercent:0}～{MaxLengthPercent:0}% までのため、テンポを合わせきれませんでした");
        }
    }

    private void ShowAll()
    {
        _viewStart = 0;
        _viewEnd = _clip!.FrameCount;
        OnPropertyChanged(nameof(ViewStart));
        OnPropertyChanged(nameof(ViewEnd));
    }

    private TimingState Capture() =>
        new(_clip, _analysis, _markers.ToArray(), _lengthPercent, _bpm, _firstBeatSeconds, _sensitivity);

    private void Restore(TimingState state)
    {
        // 解析の途中なら、その結果は捨てる（写しの解析結果を使う）
        _version++;
        bool sameClip = ReferenceEquals(_clip, state.Clip);
        bool sameCount = _markers.Length == state.Markers.Length;
        _clip = state.Clip;
        _analysis = state.Analysis;
        _markers = state.Markers.ToArray();
        _lengthPercent = state.LengthPercent;
        _bpm = state.Bpm;
        _firstBeatSeconds = state.FirstBeatSeconds;
        _sensitivity = state.Sensitivity;

        // 別の音になった・印の数が変わった（番号がずれる）ときは選択を外す。同じ音で数も同じなら選んだまま
        if (!sameClip || !sameCount)
        {
            _selected.Clear();
        }

        if (!sameClip)
        {
            _viewStart = 0;
            _viewEnd = _clip?.FrameCount ?? 0;
        }

        IsAnalyzing = false;
        OnPropertyChanged(nameof(Sensitivity));
        RaiseAll();
        AnalysisTask = _clip is not null && _analysis is null ? AnalyzeAsync(_clip, _version) : null;
    }

    private void SetView(double start, double width)
    {
        int total = _clip!.FrameCount;
        int w = (int)Math.Round(width);
        int s = (int)Math.Round(Math.Clamp(start, 0, total - w));
        _viewStart = s;
        _viewEnd = s + w;
        OnPropertyChanged(nameof(ViewStart));
        OnPropertyChanged(nameof(ViewEnd));
    }

    private void OnMarkersChanged()
    {
        OnPropertyChanged(nameof(Markers));
        OnPropertyChanged(nameof(MarkerSummary));
        OnEditsChanged();
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedIndices));
        OnPropertyChanged(nameof(MarkerSummary));
        RaiseCommands();
    }

    private void OnEditsChanged()
    {
        OnPropertyChanged(nameof(HasPendingEdits));
        RaiseCommands();
    }

    private void RaiseCommands()
    {
        foreach (RelayCommand command in _commands)
        {
            command.RaiseCanExecuteChanged();
        }
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(Clip));
        OnPropertyChanged(nameof(HasClip));
        OnPropertyChanged(nameof(DetectedText));
        OnPropertyChanged(nameof(Bpm));
        OnPropertyChanged(nameof(FirstBeatSeconds));
        OnPropertyChanged(nameof(TargetBpm));
        OnPropertyChanged(nameof(Grid));
        OnPropertyChanged(nameof(LengthPercent));
        OnPropertyChanged(nameof(ResultBpm));
        OnPropertyChanged(nameof(ViewStart));
        OnPropertyChanged(nameof(ViewEnd));
        OnMarkersChanged();
        OnSelectionChanged();
    }
}
