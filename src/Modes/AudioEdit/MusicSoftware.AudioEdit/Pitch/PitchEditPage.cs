using System.Collections.ObjectModel;
using System.Globalization;
using MusicSoftware.Audio.Music;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Core.Services;

namespace MusicSoftware.AudioEdit.Pitch;

/// <summary>音程を調べた結果。</summary>
/// <param name="Track">ピッチの線</param>
/// <param name="Segments">1音ずつの区間</param>
public sealed record PitchAnalysis(PitchTrack Track, IReadOnlyList<PitchSegment> Segments)
{
    /// <summary>音を調べる。</summary>
    public static PitchAnalysis Run(AudioClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        PitchTrack track = PitchAnalyzer.Analyze(clip.ToMono(), AudioClip.SampleRate);
        return new PitchAnalysis(track, NoteSegmenter.Segment(track));
    }
}

/// <summary>1音分の表示と編集（ピアノロールの帯1つ）。</summary>
public sealed class PitchNoteViewModel : ObservableObject
{
    private readonly PitchEditPage _owner;
    private PitchNoteEdit _edit;
    private bool _isSelected;

    internal PitchNoteViewModel(PitchEditPage owner, PitchSegment segment, double frameSeconds)
    {
        _owner = owner;
        _edit = new PitchNoteEdit(segment);
        StartSeconds = segment.StartFrame * frameSeconds;
        EndSeconds = segment.EndFrame * frameSeconds;
    }

    /// <summary>今の編集内容</summary>
    public PitchNoteEdit Edit => _edit;

    /// <summary>始まり（秒）</summary>
    public double StartSeconds { get; }

    /// <summary>終わり（秒）</summary>
    public double EndSeconds { get; }

    /// <summary>元の音程の中心（小数のノート番号）</summary>
    public double OriginalCenter => _edit.Segment.Center;

    /// <summary>編集後の音程の中心（小数のノート番号）</summary>
    public double EditedCenter => _edit.EditedCenter;

    /// <summary>上下に動かす量（半音）</summary>
    public int Shift
    {
        get => _edit.Shift;
        set => Update(_edit with { Shift = value }, ShiftName);
    }

    /// <summary>正しい音へ寄せる割合（%、0～100）</summary>
    public double CorrectionPercent
    {
        get => _edit.Correction * 100;
        set => Update(_edit with { Correction = value / 100 }, CorrectionName);
    }

    /// <summary>ビブラートの大きさ（%、0～200。100 で元のまま）</summary>
    public double VibratoPercent
    {
        get => _edit.Vibrato * 100;
        set => Update(_edit with { Vibrato = value / 100 }, VibratoName);
    }

    /// <summary>選ばれているか（画面で強調する）</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }

    /// <summary>何か編集されているか</summary>
    public bool HasEdits => _edit.HasEdits;

    /// <summary>目標の音名（例「A4」）</summary>
    public string TargetName => NoteUtil.ToName(_edit.TargetNote);

    /// <summary>元の音とのずれの表示（例「A4 +23セント」）</summary>
    public string OriginalText
    {
        get
        {
            int cents = (int)Math.Round((OriginalCenter - _edit.NearestNote) * 100);
            string sign = cents >= 0 ? "+" : "";
            return $"{NoteUtil.ToName(_edit.NearestNote)} {sign}{cents.ToString(CultureInfo.InvariantCulture)}セント";
        }
    }

    /// <summary>編集を元に戻す。</summary>
    public void Reset() => Update(new PitchNoteEdit(_edit.Segment), ResetName, merge: false);

    /// <summary>操作の名前「音程を上下」</summary>
    internal const string ShiftName = "音程を上下";

    /// <summary>操作の名前「正しい音へ寄せる」</summary>
    internal const string CorrectionName = "正しい音へ寄せる";

    /// <summary>操作の名前「ビブラートの変更」</summary>
    internal const string VibratoName = "ビブラートの変更";

    /// <summary>操作の名前「音の編集を元に戻す」</summary>
    internal const string ResetName = "音の編集を元に戻す";

    /// <summary>元に戻すとき、編集内容をそのまま置き換える（履歴には積まない）。</summary>
    internal void SetEdit(PitchNoteEdit edit)
    {
        if (edit != _edit)
        {
            _edit = edit;
            RaiseEdit();
        }
    }

    /// <summary>編集内容を置き換える（範囲外の値は収める）。</summary>
    /// <param name="edit">新しい編集内容</param>
    /// <param name="name">操作の名前（履歴に出る）</param>
    /// <param name="merge">同じ音の同じ値を続けて変えたら1手にまとめるか</param>
    internal void Update(PitchNoteEdit edit, string name = "音の編集", bool merge = true)
    {
        PitchNoteEdit clamped = edit.Clamped();
        if (clamped == _edit)
        {
            // 範囲外の値を入れたときもつまみの表示を戻すために通知する
            OnPropertyChanged(nameof(CorrectionPercent));
            OnPropertyChanged(nameof(VibratoPercent));
            OnPropertyChanged(nameof(Shift));
            return;
        }

        _edit = clamped;
        RaiseEdit();
        _owner.OnNoteChanged(this, name, merge);
    }

    private void RaiseEdit()
    {
        OnPropertyChanged(nameof(Edit));
        OnPropertyChanged(nameof(Shift));
        OnPropertyChanged(nameof(CorrectionPercent));
        OnPropertyChanged(nameof(VibratoPercent));
        OnPropertyChanged(nameof(EditedCenter));
        OnPropertyChanged(nameof(HasEdits));
        OnPropertyChanged(nameof(TargetName));
    }
}

/// <summary>音程ページの元に戻すための写し（音・ピッチの線・1音ずつの編集内容）。</summary>
internal sealed record PitchState(AudioClip? Clip, PitchTrack? Track, PitchNoteEdit[] Edits)
{
    /// <inheritdoc />
    public bool Equals(PitchState? other) =>
        other is not null
        && ReferenceEquals(Clip, other.Clip)
        && ReferenceEquals(Track, other.Track)
        && Edits.AsSpan().SequenceEqual(other.Edits);

    /// <inheritdoc />
    public override int GetHashCode() => Edits.Length;
}

/// <summary>
/// オーディオ編集の「音程」ページ（Flex Pitch 風）。開いた音の音程を調べて1音ずつの帯にし、
/// 帯ごとに「正しい音へ寄せる」「上下に動かす」「ビブラートの大きさ」を編集する。
/// </summary>
public sealed class PitchEditPage : ObservableObject, IUndoableEditPage
{
    private readonly Func<Func<PitchAnalysis>, Task<PitchAnalysis>> _runInBackground;
    private readonly PageUndoRecorder<PitchState> _undo;
    private AudioClip? _clip;
    private PitchTrack? _track;
    private PitchNoteViewModel? _selected;
    private bool _isAnalyzing;
    private string _statusText = "音声ファイルを開くと、音程を調べて1音ずつ表示します。";
    private int _version;
    private int _curveVersion;

    /// <summary>作成する。</summary>
    /// <param name="runInBackground">音程を調べる重い処理を計算用のスレッドで動かす（null なら Task.Run。テストでは同期で動かす）</param>
    public PitchEditPage(Func<Func<PitchAnalysis>, Task<PitchAnalysis>>? runInBackground = null)
    {
        _runInBackground = runInBackground ?? (work => Task.Run(work));
        ShiftUpCommand = new RelayCommand(() => ShiftSelected(1), () => _selected is not null);
        ShiftDownCommand = new RelayCommand(() => ShiftSelected(-1), () => _selected is not null);
        ResetSelectedCommand = new RelayCommand(() => _selected!.Reset(), () => _selected is not null);
        CorrectAllCommand = new RelayCommand(CorrectAll, () => Notes.Count > 0);
        ResetAllCommand = new RelayCommand(ResetAll, () => HasPendingEdits);
        _undo = new PageUndoRecorder<PitchState>(Capture, Restore);
    }

    /// <inheritdoc />
    public UndoHistory? History
    {
        get => _undo.History;
        set => _undo.History = value;
    }

    /// <inheritdoc />
    public string Title => AudioEditMode.PitchTitle;

    /// <summary>1音ずつの帯（時間の順）</summary>
    public ObservableCollection<PitchNoteViewModel> Notes { get; } = new();

    /// <summary>ピッチの線（まだ調べていないときは null）</summary>
    public PitchTrack? Track => _track;

    /// <summary>音の長さ（秒）</summary>
    public double DurationSeconds { get; private set; }

    /// <summary>音程を調べている途中か</summary>
    public bool IsAnalyzing
    {
        get => _isAnalyzing;
        private set => SetProperty(ref _isAnalyzing, value);
    }

    /// <summary>状態の説明</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>選んでいる帯</summary>
    public PitchNoteViewModel? SelectedNote
    {
        get => _selected;
        set
        {
            if (value is not null && !Notes.Contains(value))
            {
                return;
            }

            PitchNoteViewModel? old = _selected;
            if (SetProperty(ref _selected, value))
            {
                if (old is not null)
                {
                    old.IsSelected = false;
                }

                if (value is not null)
                {
                    value.IsSelected = true;
                }

                OnPropertyChanged(nameof(HasSelection));
                RaiseCommands();
            }
        }
    }

    /// <summary>帯を選んでいるか</summary>
    public bool HasSelection => _selected is not null;

    /// <summary>編集のたびに増える番号（画面の描き直しの合図）</summary>
    public int CurveVersion => _curveVersion;

    /// <inheritdoc />
    public bool HasPendingEdits => Notes.Any(n => n.HasEdits);

    /// <summary>表示する音域の一番下（ノート番号）</summary>
    public int LowestNote { get; private set; } = 57;

    /// <summary>表示する音域の一番上（ノート番号）</summary>
    public int HighestNote { get; private set; } = 81;

    /// <summary>選んだ帯を半音上げる</summary>
    public RelayCommand ShiftUpCommand { get; }

    /// <summary>選んだ帯を半音下げる</summary>
    public RelayCommand ShiftDownCommand { get; }

    /// <summary>選んだ帯の編集を元に戻す</summary>
    public RelayCommand ResetSelectedCommand { get; }

    /// <summary>すべての帯を正しい音へ 100% 寄せる</summary>
    public RelayCommand CorrectAllCommand { get; }

    /// <summary>すべての帯の編集を元に戻す</summary>
    public RelayCommand ResetAllCommand { get; }

    /// <inheritdoc />
    public void Load(AudioClip? clip) => _ = LoadAsync(clip);

    /// <summary>音を読み込んで音程を調べる（終わるまで待てるようにしたもの）。</summary>
    public async Task LoadAsync(AudioClip? clip)
    {
        int version = ++_version;
        SelectedNote = null;
        Notes.Clear();
        _clip = clip;
        _track = null;
        DurationSeconds = clip?.DurationSeconds ?? 0;
        OnPropertyChanged(nameof(DurationSeconds));
        OnPropertyChanged(nameof(Track));
        RaiseEditsChanged();
        _undo.Reset();
        if (clip is null)
        {
            IsAnalyzing = false;
            StatusText = "音声ファイルを開くと、音程を調べて1音ずつ表示します。";
            return;
        }

        IsAnalyzing = true;
        StatusText = "音程を調べています…";
        PitchAnalysis analysis;
        try
        {
            analysis = await _runInBackground(() => PitchAnalysis.Run(clip)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            if (version == _version)
            {
                IsAnalyzing = false;
                StatusText = FailureExplainer.Short("音程を調べられませんでした", ex);
            }

            return;
        }

        if (version != _version)
        {
            // 調べている間に別の音が開かれた
            return;
        }

        ApplyAnalysis(analysis);
    }

    /// <summary>調べた結果を帯にする。</summary>
    private void ApplyAnalysis(PitchAnalysis analysis)
    {
        _track = analysis.Track;
        foreach (PitchSegment segment in analysis.Segments)
        {
            Notes.Add(new PitchNoteViewModel(this, segment, analysis.Track.FrameSeconds));
        }

        UpdateRange();
        IsAnalyzing = false;
        StatusText = FoundMessage();
        OnPropertyChanged(nameof(Track));
        RaiseEditsChanged();
        _undo.Reset();   // 調べた結果は操作ではないので積まない
    }

    /// <inheritdoc />
    public object CaptureSnapshot() => Capture();

    /// <inheritdoc />
    public void RestoreSnapshot(object snapshot)
    {
        if (snapshot is PitchState state)
        {
            Restore(state);
            _undo.Reset();
        }
    }

    /// <summary>帯のドラッグを始める（離すまで履歴に積まない）。</summary>
    public void BeginNoteDrag() => _undo.BeginGesture();

    /// <summary>帯のドラッグを終える（動かしていれば「音程を上下」を1手として積む）。</summary>
    public void EndNoteDrag() => _undo.EndGesture(PitchNoteViewModel.ShiftName);

    /// <inheritdoc />
    public Func<AudioClip, AudioClip> CreateRenderer()
    {
        PitchTrack? track = _track;
        PitchNoteEdit[] edits = Notes.Select(n => n.Edit).ToArray();
        if (track is null || !edits.Any(e => e.HasEdits))
        {
            return clip => clip;
        }

        float[] curve = PitchShiftCurve.Build(track, edits);
        return clip => PitchRenderer.Render(clip, track, curve);
    }

    /// <summary>指定した時刻（秒）にある帯を返す（なければ null）。</summary>
    public PitchNoteViewModel? NoteAt(double seconds) =>
        Notes.FirstOrDefault(n => seconds >= n.StartSeconds && seconds < n.EndSeconds);

    /// <summary>その帯の区切りごとの元の音程と編集後の音程（描画用。音程がない所は NaN）。</summary>
    public (double Seconds, double Original, double Edited)[] CurvePoints(PitchNoteViewModel note)
    {
        ArgumentNullException.ThrowIfNull(note);
        PitchTrack track = _track!;
        PitchSegment segment = note.Edit.Segment;
        var points = new (double, double, double)[segment.Length];
        for (int i = 0; i < points.Length; i++)
        {
            int frame = segment.StartFrame + i;
            float original = track[frame];
            points[i] = ((frame + 0.5) * track.FrameSeconds, original, note.Edit.EditedNoteAt(original));
        }

        return points;
    }

    /// <summary>帯の編集が変わった。</summary>
    internal void OnNoteChanged(PitchNoteViewModel note, string name, bool merge)
    {
        UpdateRange();
        RaiseEditsChanged();
        _undo.Record(name, merge ? (note, name) : null);
    }

    /// <summary>選んだ帯を動かす（コマンドが選んでいるときだけ呼ぶ）。</summary>
    private void ShiftSelected(int delta) => _selected!.Shift += delta;

    private void CorrectAll()
    {
        using (_undo.Suspend())
        {
            foreach (PitchNoteViewModel note in Notes)
            {
                note.CorrectionPercent = 100;
            }
        }

        _undo.Record("すべて正しい音へ寄せる");
    }

    private void ResetAll()
    {
        using (_undo.Suspend())
        {
            foreach (PitchNoteViewModel note in Notes)
            {
                note.Reset();
            }
        }

        _undo.Record("音程をすべて元に戻す");
    }

    private string FoundMessage() => Notes.Count > 0
        ? $"{Notes.Count} 個の音が見つかりました。帯をクリックして選び、上下にドラッグ（または ↑↓）で音程を変えます。"
        : "音程のある音が見つかりませんでした（和音・雑音・無音は1音ずつに区切れません）。";

    private PitchState Capture() => new(_clip, _track, Notes.Select(n => n.Edit).ToArray());

    private void Restore(PitchState state)
    {
        // 調べている途中なら、その結果は捨てる（写しの結果を使う）
        _version++;
        bool sameNotes = ReferenceEquals(_track, state.Track)
            && Notes.Count == state.Edits.Length
            && Notes.Select(n => n.Edit.Segment).SequenceEqual(state.Edits.Select(e => e.Segment));
        _clip = state.Clip;
        _track = state.Track;
        DurationSeconds = state.Clip?.DurationSeconds ?? 0;
        if (sameNotes)
        {
            // 同じ帯なら編集内容だけ戻す（選んだ帯もそのまま）
            for (int i = 0; i < state.Edits.Length; i++)
            {
                Notes[i].SetEdit(state.Edits[i]);
            }
        }
        else
        {
            SelectedNote = null;
            Notes.Clear();
            if (state.Track is { } track)
            {
                foreach (PitchNoteEdit edit in state.Edits)
                {
                    var note = new PitchNoteViewModel(this, edit.Segment, track.FrameSeconds);
                    note.SetEdit(edit);
                    Notes.Add(note);
                }
            }
        }

        OnPropertyChanged(nameof(DurationSeconds));
        OnPropertyChanged(nameof(Track));
        UpdateRange();
        RaiseEditsChanged();
        if (state.Clip is not null && state.Track is null)
        {
            // 写しは調べている途中だった
            _ = LoadAsync(state.Clip);
        }
        else
        {
            IsAnalyzing = false;
            StatusText = state.Track is null
                ? "音声ファイルを開くと、音程を調べて1音ずつ表示します。"
                : FoundMessage();
        }
    }

    /// <summary>元と編集後のすべての帯が入るように音域を決める（上下 2 半音の余白、最低 2 オクターブ）。</summary>
    private void UpdateRange()
    {
        int low = 57;
        int high = 81;
        if (Notes.Count > 0)
        {
            double min = Notes.Min(n => Math.Min(n.OriginalCenter, n.EditedCenter));
            double max = Notes.Max(n => Math.Max(n.OriginalCenter, n.EditedCenter));
            low = (int)Math.Floor(min) - 2;
            high = (int)Math.Ceiling(max) + 2;
            if (high - low < 24)
            {
                int middle = (low + high) / 2;
                low = middle - 12;
                high = middle + 12;
            }
        }

        LowestNote = Math.Max(NoteUtil.MinNote, low);
        HighestNote = Math.Min(NoteUtil.MaxNote, Math.Max(high, LowestNote + 1));
        OnPropertyChanged(nameof(LowestNote));
        OnPropertyChanged(nameof(HighestNote));
    }

    private void RaiseEditsChanged()
    {
        _curveVersion++;
        OnPropertyChanged(nameof(CurveVersion));
        OnPropertyChanged(nameof(HasPendingEdits));
        RaiseCommands();
    }

    private void RaiseCommands()
    {
        ShiftUpCommand.RaiseCanExecuteChanged();
        ShiftDownCommand.RaiseCanExecuteChanged();
        ResetSelectedCommand.RaiseCanExecuteChanged();
        CorrectAllCommand.RaiseCanExecuteChanged();
        ResetAllCommand.RaiseCanExecuteChanged();
    }
}
