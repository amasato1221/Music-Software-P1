using System.Globalization;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.AudioEdit.Cut;

/// <summary>切り貼りページの元に戻すための写し（元の音と操作の一覧）。操作を足した後の音は持たず、戻すときに作り直す。</summary>
internal sealed record CutState(AudioClip? Clip, CutOperation[] Operations)
{
    /// <inheritdoc />
    public bool Equals(CutState? other) =>
        other is not null
        && ReferenceEquals(Clip, other.Clip)
        && Operations.AsSpan().SequenceEqual(other.Operations);

    /// <inheritdoc />
    public override int GetHashCode() => Operations.Length;
}

/// <summary>
/// ページ「切り貼り」（Issue #170）：波形をドラッグして範囲を選び、範囲だけ残す・消して詰める・無音にする・フェード・
/// 音量をそろえる・前後の無音を自動で切る。操作はその場でページの波形に反映し（元の音＋操作の一覧で持つ）、1手ずつ元に戻せる。
/// 「編集を確定」で今の音に書き込む。
/// </summary>
public sealed class CutPageViewModel : ObservableObject, IUndoableEditPage
{
    /// <summary>表示範囲の最小の幅（フレーム、0.1 秒）</summary>
    public const int MinViewFrames = AudioClip.SampleRate / 10;

    private readonly IStatusReporter _status;
    private readonly List<RelayCommand> _commands = new();
    private readonly PageUndoRecorder<CutState> _undo;
    private AudioClip? _clip;
    private AudioClip? _result;
    private CutOperation[] _operations = Array.Empty<CutOperation>();
    private int _selectionStart;
    private int _selectionEnd;
    private int _viewStart;
    private int _viewEnd;

    /// <summary>作成する。</summary>
    /// <param name="status">ステータスバー</param>
    public CutPageViewModel(IStatusReporter status)
    {
        _status = status ?? throw new ArgumentNullException(nameof(status));
        KeepCommand = Command(() => AddRange(CutKind.KeepRange, "範囲だけ残す"), () => HasSelection);
        DeleteCommand = Command(() => AddRange(CutKind.DeleteRange, "範囲を消して詰める"), () => HasSelection);
        SilenceCommand = Command(() => AddRange(CutKind.SilenceRange, "範囲を無音にする"), () => HasSelection);
        FadeInCommand = Command(() => AddRange(CutKind.FadeIn, "フェードイン"), () => HasSelection);
        FadeOutCommand = Command(() => AddRange(CutKind.FadeOut, "フェードアウト"), () => HasSelection);
        NormalizeCommand = Command(Normalize, () => HasClip);
        TrimSilenceCommand = Command(TrimSilence, () => HasClip);
        ResetAllCommand = Command(ResetAll, () => HasPendingEdits);
        SelectAllCommand = Command(SelectAll, () => HasClip);
        ShowAllCommand = Command(ShowAll, () => HasClip);
        _undo = new PageUndoRecorder<CutState>(Capture, Restore);
    }

    /// <inheritdoc />
    public string Title => AudioEditMode.CutTitle;

    /// <inheritdoc />
    public bool HasPendingEdits => _operations.Length > 0;

    /// <inheritdoc />
    public UndoHistory? History
    {
        get => _undo.History;
        set => _undo.History = value;
    }

    /// <summary>元の音（確定済みの音。なければ null）</summary>
    public AudioClip? Clip => _clip;

    /// <summary>音があるか</summary>
    public bool HasClip => _clip is not null;

    /// <summary>操作をかけた後の音（なければ null）</summary>
    public AudioClip? Result => _result;

    /// <summary>まだ確定していない操作（かけた順）</summary>
    public IReadOnlyList<CutOperation> Operations => _operations;

    /// <summary>選んだ範囲の始まり（操作をかけた後の音のフレーム）</summary>
    public int SelectionStart => _selectionStart;

    /// <summary>選んだ範囲の終わり（含まない）</summary>
    public int SelectionEnd => _selectionEnd;

    /// <summary>範囲を選んでいるか（幅 1 フレーム以上）</summary>
    public bool HasSelection => _selectionEnd > _selectionStart;

    /// <summary>選んだ範囲の表示（例「0:01.20 ～ 0:03.45（2.25 秒）」、なければ「範囲なし」）</summary>
    public string SelectionText => HasSelection
        ? string.Create(CultureInfo.InvariantCulture, $"{FormatTime(_selectionStart)} ～ {FormatTime(_selectionEnd)}（{(_selectionEnd - _selectionStart) / (double)AudioClip.SampleRate:0.00} 秒）")
        : "範囲なし（波形をドラッグして選びます）";

    /// <summary>操作をかけた後の長さの表示</summary>
    public string ResultDurationText => _result is null ? "－" : FormatTime(_result.FrameCount);

    /// <summary>表示範囲の始まり（フレーム）</summary>
    public int ViewStart => _viewStart;

    /// <summary>表示範囲の終わり（フレーム、含まない）</summary>
    public int ViewEnd => _viewEnd;

    /// <summary>範囲だけ残す（前後を切る）</summary>
    public RelayCommand KeepCommand { get; }

    /// <summary>範囲を消して詰める</summary>
    public RelayCommand DeleteCommand { get; }

    /// <summary>範囲を無音にする</summary>
    public RelayCommand SilenceCommand { get; }

    /// <summary>範囲でフェードイン</summary>
    public RelayCommand FadeInCommand { get; }

    /// <summary>範囲でフェードアウト</summary>
    public RelayCommand FadeOutCommand { get; }

    /// <summary>音量をそろえる（範囲を選んでいればその範囲、なければ全体）</summary>
    public RelayCommand NormalizeCommand { get; }

    /// <summary>前後の無音を自動で切る</summary>
    public RelayCommand TrimSilenceCommand { get; }

    /// <summary>まだ確定していない操作をすべて取り消す</summary>
    public RelayCommand ResetAllCommand { get; }

    /// <summary>全体を選ぶ</summary>
    public RelayCommand SelectAllCommand { get; }

    /// <summary>全体を表示する</summary>
    public RelayCommand ShowAllCommand { get; }

    /// <inheritdoc />
    public void Load(AudioClip? clip)
    {
        _clip = clip;
        _operations = Array.Empty<CutOperation>();
        _result = clip;
        ResetView();
        ClearSelectionCore();
        RaiseAll();
        _undo.Reset();
    }

    /// <inheritdoc />
    public Func<AudioClip, AudioClip> CreateRenderer()
    {
        // 今の操作の写しを取る（計算用のスレッドではページに触れない）
        CutOperation[] operations = _operations.ToArray();
        return clip => CutOperation.ApplyAll(clip, operations);
    }

    /// <inheritdoc />
    public object CaptureSnapshot() => Capture();

    /// <inheritdoc />
    public void RestoreSnapshot(object snapshot)
    {
        if (snapshot is CutState state)
        {
            Restore(state);
            _undo.Reset();
        }
    }

    /// <summary>範囲を選ぶ（順番は問わない。音の長さに収める）。</summary>
    public void Select(int fromFrame, int toFrame)
    {
        if (_result is null)
        {
            return;
        }

        int a = Math.Clamp(Math.Min(fromFrame, toFrame), 0, _result.FrameCount);
        int b = Math.Clamp(Math.Max(fromFrame, toFrame), 0, _result.FrameCount);
        if (a != _selectionStart || b != _selectionEnd)
        {
            _selectionStart = a;
            _selectionEnd = b;
            OnSelectionChanged();
        }
    }

    /// <summary>選択を外す。</summary>
    public void ClearSelection()
    {
        if (HasSelection || _selectionStart != 0)
        {
            ClearSelectionCore();
            OnSelectionChanged();
        }
    }

    /// <summary>表示範囲を拡大・縮小する（<paramref name="factor"/> が 1 より小さいと拡大）。</summary>
    public void Zoom(int centerFrame, double factor)
    {
        if (_result is not { FrameCount: > 0 } result || factor <= 0)
        {
            return;
        }

        int total = result.FrameCount;
        double width = Math.Clamp((_viewEnd - _viewStart) * factor, Math.Min(MinViewFrames, total), total);
        double ratio = (double)(centerFrame - _viewStart) / (_viewEnd - _viewStart);
        SetView(centerFrame - width * Math.Clamp(ratio, 0, 1), width);
    }

    /// <summary>表示範囲を動かす（フレーム、マイナスは前へ）。</summary>
    public void Pan(int deltaFrames)
    {
        if (_result is { FrameCount: > 0 })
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

    private void AddRange(CutKind kind, string name) => Add(new CutOperation(kind, _selectionStart, _selectionEnd), name);

    private void Normalize()
    {
        // 範囲を選んでいなければ全体
        (int start, int end) = HasSelection ? (_selectionStart, _selectionEnd) : (0, _result!.FrameCount);
        Add(new CutOperation(CutKind.Normalize, start, end), "音量をそろえる");
    }

    private void TrimSilence()
    {
        AudioClip result = _result!;
        if (SilenceTrimmer.FindContent(result) is not { } content)
        {
            _status.Report("全体が無音のため、切りませんでした");
            return;
        }

        if (content.Start == 0 && content.End == result.FrameCount)
        {
            _status.Report("前後に切る無音はありませんでした");
            return;
        }

        Add(new CutOperation(CutKind.KeepRange, content.Start, content.End), "前後の無音を切る");
    }

    private void Add(CutOperation operation, string name)
    {
        AudioClip before = _result!;
        AudioClip after = operation.Apply(before);
        if (ReferenceEquals(after, before))
        {
            // 変わらない操作（無音の範囲の音量をそろえるなど）は足さない
            _status.Report($"「{name}」で変わる所がありませんでした");
            return;
        }

        _operations = _operations.Append(operation).ToArray();
        SetResult(after);

        // 消したり残したりした後は、選んだ範囲が意味を失うので外す（無音・フェード・音量は同じ範囲を選んだまま）
        if (operation.Kind is CutKind.KeepRange or CutKind.DeleteRange)
        {
            ClearSelectionCore();
        }

        RaiseAll();
        _undo.Record(name);
        _status.Report($"{name}：{ResultDurationText}");
    }

    private void ResetAll()
    {
        _operations = Array.Empty<CutOperation>();
        SetResult(_clip);
        ClearSelectionCore();
        RaiseAll();
        _undo.Record("切り貼りをすべて元に戻す");
    }

    private void SelectAll() => Select(0, _result!.FrameCount);

    private void ShowAll()
    {
        ResetView();
        OnPropertyChanged(nameof(ViewStart));
        OnPropertyChanged(nameof(ViewEnd));
    }

    private CutState Capture() => new(_clip, _operations.ToArray());

    private void Restore(CutState state)
    {
        _clip = state.Clip;
        _operations = state.Operations.ToArray();
        SetResult(state.Clip is null ? null : CutOperation.ApplyAll(state.Clip, _operations));
        RaiseAll();
    }

    /// <summary>操作をかけた後の音を入れ替える。表示範囲と選択は新しい長さに収める。</summary>
    private void SetResult(AudioClip? result)
    {
        _result = result;
        int total = result?.FrameCount ?? 0;
        _selectionStart = Math.Min(_selectionStart, total);
        _selectionEnd = Math.Min(_selectionEnd, total);
        if (_viewEnd > total || _viewEnd - _viewStart <= 0)
        {
            ResetView();
        }
    }

    private void ResetView()
    {
        _viewStart = 0;
        _viewEnd = _result?.FrameCount ?? 0;
    }

    private void SetView(double start, double width)
    {
        int total = _result!.FrameCount;
        int w = (int)Math.Round(width);
        int s = (int)Math.Round(Math.Clamp(start, 0, total - w));
        _viewStart = s;
        _viewEnd = s + w;
        OnPropertyChanged(nameof(ViewStart));
        OnPropertyChanged(nameof(ViewEnd));
    }

    private void ClearSelectionCore()
    {
        _selectionStart = 0;
        _selectionEnd = 0;
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectionStart));
        OnPropertyChanged(nameof(SelectionEnd));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionText));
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
        OnPropertyChanged(nameof(Result));
        OnPropertyChanged(nameof(Operations));
        OnPropertyChanged(nameof(HasPendingEdits));
        OnPropertyChanged(nameof(ResultDurationText));
        OnPropertyChanged(nameof(ViewStart));
        OnPropertyChanged(nameof(ViewEnd));
        OnSelectionChanged();
    }

    private static string FormatTime(int frames)
    {
        var t = TimeSpan.FromSeconds((double)frames / AudioClip.SampleRate);
        return string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 10:00}");
    }
}
