using System.Collections.ObjectModel;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Automation;

/// <summary>
/// 選択中のトラックのオートメーション（レーンの一覧・追加・削除・表示切替・マウスでの描画・つまみの動きの記録）。
/// 時間の位置と画面の座標の変換は画面側が行い、ここでは位置（ティック）と値（0～1）で受け取る。
/// </summary>
public sealed class AutomationViewModel : ObservableObject
{
    /// <summary>描いた線を間引くときの値の許容差</summary>
    public const double DrawThinTolerance = 0.005;

    private readonly SequencerDocument _doc;
    private readonly Func<int> _gridTicks;
    private readonly Func<bool> _isPlaying;
    private readonly Func<long> _position;
    private AutomationParameterInfo? _selectedAddParameter;
    private bool _isWriteEnabled;
    private bool _isPanelVisible = true;

    // マウスでの編集中の状態
    private AutomationLane? _editLane;
    private List<AutomationPoint>? _editBefore;
    private EditMode _editMode;
    private int _moveIndex;
    private bool _moved;
    private readonly SortedDictionary<long, double> _stroke = new();

    /// <summary>作成する。</summary>
    /// <param name="doc">編集中のデータ</param>
    /// <param name="gridTicks">グリッドの長さ（点を置く位置を合わせる）</param>
    /// <param name="isPlaying">再生中か</param>
    /// <param name="position">再生位置（ティック）</param>
    public AutomationViewModel(SequencerDocument doc, Func<int> gridTicks, Func<bool> isPlaying, Func<long> position)
    {
        _doc = doc ?? throw new ArgumentNullException(nameof(doc));
        _gridTicks = gridTicks ?? throw new ArgumentNullException(nameof(gridTicks));
        _isPlaying = isPlaying ?? throw new ArgumentNullException(nameof(isPlaying));
        _position = position ?? throw new ArgumentNullException(nameof(position));
        AddLaneCommand = new RelayCommand(() => AddLane(), () => SelectedAddParameter is not null);
        RemoveLaneCommand = new RelayCommand(p => RemoveLane(p as AutomationLaneItem), p => p is AutomationLaneItem);
        doc.Changed += (_, _) => Refresh();
        doc.SelectedTrackChanged += (_, _) => Refresh();
        doc.ProjectReplaced += (_, _) => DiscardRecording();
        Refresh();
    }

    private enum EditMode
    {
        None,
        Move,
        Draw,
    }

    /// <summary>
    /// 音量・パン以外にオートメーションできるパラメーターを返すもの（ミキサーがつなぐ）。
    /// null なら音量・パンだけ。
    /// </summary>
    public Func<SequencerTrack, IEnumerable<AutomationParameterInfo>>? ExtraParameters { get; set; }

    /// <summary>つまみの動きの記録</summary>
    public AutomationRecorder Recorder { get; } = new();

    /// <summary>選択中のトラックのレーン（表示しないものも含む）</summary>
    public ObservableCollection<AutomationLaneItem> Lanes { get; } = new();

    /// <summary>表示するレーン（上から順）</summary>
    public IReadOnlyList<AutomationLaneItem> VisibleLanes => Lanes.Where(l => l.IsVisible).ToList();

    /// <summary>まだレーンのないパラメーター（追加の候補）</summary>
    public IReadOnlyList<AutomationParameterInfo> AddableParameters
    {
        get
        {
            if (_doc.SelectedTrack is not { } track)
            {
                return Array.Empty<AutomationParameterInfo>();
            }

            return ParametersFor(track).Where(p => track.FindLane(p.Id) is null).ToList();
        }
    }

    /// <summary>追加するパラメーター</summary>
    public AutomationParameterInfo? SelectedAddParameter
    {
        get => _selectedAddParameter;
        set
        {
            if (SetProperty(ref _selectedAddParameter, value))
            {
                AddLaneCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>オートメーションの欄を表示するか</summary>
    public bool IsPanelVisible
    {
        get => _isPanelVisible;
        set
        {
            if (SetProperty(ref _isPanelVisible, value))
            {
                Invalidate();
            }
        }
    }

    /// <summary>再生中のつまみの動きを記録するか</summary>
    public bool IsWriteEnabled
    {
        get => _isWriteEnabled;
        set => SetProperty(ref _isWriteEnabled, value);
    }

    /// <summary>レーンを加える</summary>
    public RelayCommand AddLaneCommand { get; }

    /// <summary>レーンを消す（引数は AutomationLaneItem）</summary>
    public RelayCommand RemoveLaneCommand { get; }

    /// <summary>マウスで編集中か</summary>
    public bool IsEditing => _editMode != EditMode.None;

    /// <summary>描き直しが必要になった（点の編集中など）</summary>
    public event EventHandler? Invalidated;

    /// <summary>トラックでオートメーションできるパラメーター（音量・パン＋ミキサーのもの）。</summary>
    public IReadOnlyList<AutomationParameterInfo> ParametersFor(SequencerTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var list = AutomationParameters.BuiltIn.ToList();
        if (ExtraParameters is { } extra)
        {
            list.AddRange(extra(track).Where(p => p is not null && !list.Any(b => b.Id == p.Id)));
        }

        // MIDI のトラックは、ペダル・ピッチベンド・モジュレーションも描ける（最後に並べる。Issue #165）
        if (!track.IsAudio)
        {
            list.AddRange(MidiControllerLanes.All.Where(m => !list.Any(b => b.Id == m.Id)));
        }

        return list;
    }

    /// <summary>ID からパラメーターの情報を探す。見つからなければ ID をそのまま名前にした情報を返す。</summary>
    public AutomationParameterInfo InfoFor(SequencerTrack track, string id) =>
        ParametersFor(track).FirstOrDefault(p => p.Id == id) ?? new AutomationParameterInfo(id, id, 0.5, AutomationParameters.FormatPercent);

    /// <summary>選択中のパラメーターのレーンを選択中のトラックに加える。</summary>
    /// <returns>加えたら true</returns>
    public bool AddLane()
    {
        if (_doc.SelectedTrack is not { } track || SelectedAddParameter is not { } info || track.FindLane(info.Id) is not null)
        {
            return false;
        }

        _doc.History.Execute(new AddAutomationLaneCommand(track, new AutomationLane(info.Id)));
        return true;
    }

    /// <summary>レーンを消す。</summary>
    /// <returns>消したら true</returns>
    public bool RemoveLane(AutomationLaneItem? item)
    {
        if (item is null || _doc.SelectedTrack is not { } track || !track.Automation.Contains(item.Lane))
        {
            return false;
        }

        CancelEdit();
        _doc.History.Execute(new RemoveAutomationLaneCommand(track, item.Lane));
        return true;
    }

    /// <summary>表示の状態を変えた（元に戻す履歴には残さない）。</summary>
    internal void OnVisibilityChanged()
    {
        _doc.MarkSettingsChanged();
    }

    // ───── マウスでの編集 ─────

    /// <summary>
    /// マウスを押した。点の上なら点の移動、そうでなければ線の描画を始める（動かさずに離せば点を1つ置く）。
    /// </summary>
    /// <param name="item">レーン</param>
    /// <param name="tick">位置</param>
    /// <param name="value">値（0～1）</param>
    /// <param name="tickTolerance">点に当たったとみなす位置の差</param>
    /// <param name="valueTolerance">点に当たったとみなす値の差</param>
    /// <returns>編集を始めたら true</returns>
    public bool MouseDown(AutomationLaneItem item, double tick, double value, double tickTolerance, double valueTolerance)
    {
        ArgumentNullException.ThrowIfNull(item);
        CancelEdit();
        _editLane = item.Lane;
        _editBefore = item.Lane.Points.ToList();
        _moved = false;
        int hit = AutomationCurve.HitTest(_editBefore, tick, value, tickTolerance, valueTolerance);
        if (hit >= 0)
        {
            _editMode = EditMode.Move;
            _moveIndex = hit;
        }
        else
        {
            _editMode = EditMode.Draw;
            _stroke.Clear();
            long snapped = Snap(tick);
            _stroke[snapped] = AutomationCurve.ClampValue(value);
            ApplyStroke();
        }

        Invalidate();
        return true;
    }

    /// <summary>マウスを動かした（編集中でなければ何もしない）。</summary>
    public void MouseMove(double tick, double value)
    {
        if (_editLane is null || _editBefore is null)
        {
            return;
        }

        _moved = true;
        if (_editMode == EditMode.Move)
        {
            _editLane.Points = AutomationCurve.Move(_editBefore, _moveIndex, Snap(tick), value);
        }
        else
        {
            // 描いている線は、グリッドに合わせずマウスの位置どおりに点を打つ
            _stroke[Math.Max(0, (long)Math.Round(tick))] = AutomationCurve.ClampValue(value);
            ApplyStroke();
        }

        Invalidate();
    }

    /// <summary>マウスを離した。編集の結果を元に戻す履歴に積む。</summary>
    /// <returns>点が変わったら true</returns>
    public bool MouseUp()
    {
        if (_editLane is not { } lane || _editBefore is not { } before)
        {
            return false;
        }

        if (_editMode == EditMode.Draw && _moved)
        {
            // 描いた線の点を間引いて確定する
            var stroke = _stroke.Select(p => new AutomationPoint(p.Key, p.Value)).ToList();
            lane.Points = AutomationCurve.ReplaceRange(before, stroke[0].Tick, stroke[^1].Tick, AutomationCurve.Thin(stroke, DrawThinTolerance));
        }

        string name = _editMode switch
        {
            EditMode.Move => "オートメーションの点の移動",
            _ => _moved ? "オートメーションの線の描画" : "オートメーションの点の追加",
        };
        ResetEdit();
        if (lane.Points.SequenceEqual(before))
        {
            Invalidate();
            return false;
        }

        _doc.History.Record(new SetAutomationPointsCommand(lane, before, lane.Points, name));
        return true;
    }

    /// <summary>編集を取りやめて元の点に戻す（編集中でなければ何もしない）。</summary>
    public void CancelEdit()
    {
        if (_editLane is { } lane && _editBefore is { } before)
        {
            lane.Points = before;
            ResetEdit();
            Invalidate();
        }
    }

    /// <summary>指定位置の近くの点を消す（右クリック）。</summary>
    /// <returns>消したら true</returns>
    public bool RemovePointAt(AutomationLaneItem item, double tick, double value, double tickTolerance, double valueTolerance)
    {
        ArgumentNullException.ThrowIfNull(item);
        CancelEdit();
        int hit = AutomationCurve.HitTest(item.Lane.Points, tick, value, tickTolerance, valueTolerance);
        if (hit < 0)
        {
            return false;
        }

        _doc.History.Execute(new SetAutomationPointsCommand(item.Lane, item.Lane.Points, AutomationCurve.RemoveAt(item.Lane.Points, hit), "オートメーションの点の削除"));
        return true;
    }

    // ───── つまみの動きの記録 ─────

    /// <summary>
    /// トラックのつまみ（音量・パン）が動いた。記録が ON で再生中なら記録する。
    /// 記録を始めたパラメーターは、再生を止めるまでレーンではなくつまみの値で鳴らす。
    /// </summary>
    /// <returns>記録したら true</returns>
    public bool OnKnobChanged(SequencerTrack track, string parameterId, double value)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (!IsWriteEnabled || !_isPlaying())
        {
            return false;
        }

        if (!Recorder.IsRecording)
        {
            Recorder.Start();
        }

        return Recorder.Write(track, parameterId, _position(), value);
    }

    /// <summary>記録中のパラメーターか（再生用のデータを作るときに使う）。</summary>
    public bool IsTouched(SequencerTrack track, string parameterId) => Recorder.IsTouched(track, parameterId);

    /// <summary>
    /// 再生を止めた。記録した動きをレーンに書き込み、1回の操作として元に戻す履歴に積む。
    /// レーンがなければ作る。削除済みのトラックの記録は捨てる。
    /// </summary>
    /// <returns>書き込んだレーンの数</returns>
    public int FinishRecording(long stopTick)
    {
        IReadOnlyList<AutomationTake> takes = Recorder.Stop(stopTick);
        var parts = new List<IEditCommand>();
        int lanes = 0;
        foreach (IGrouping<(SequencerTrack Track, string ParameterId), AutomationTake> group in takes.GroupBy(t => (t.Track, t.ParameterId)))
        {
            SequencerTrack track = group.Key.Track;
            if (!_doc.Project.Tracks.Contains(track))
            {
                continue;
            }

            AutomationLane? lane = track.FindLane(group.Key.ParameterId);
            if (lane is null)
            {
                lane = new AutomationLane(group.Key.ParameterId);
                parts.Add(new AddAutomationLaneCommand(track, lane));
            }

            List<AutomationPoint> after = lane.Points.ToList();
            foreach (AutomationTake take in group)
            {
                after = AutomationCurve.ReplaceRange(after, take.StartTick, take.EndTick, take.Points);
            }

            parts.Add(new SetAutomationPointsCommand(lane, lane.Points, after, "オートメーションの記録"));
            lanes++;
        }

        if (parts.Count > 0)
        {
            _doc.History.Execute(new RecordAutomationCommand(parts));
        }

        return lanes;
    }

    /// <summary>記録を捨てる（読み込み・新規のとき）。</summary>
    public void DiscardRecording()
    {
        Recorder.Stop(0);
        CancelEdit();
    }

    /// <summary>レーンの一覧を選択中のトラックに合わせる。</summary>
    public void Refresh()
    {
        SequencerTrack? track = _doc.SelectedTrack;
        IReadOnlyList<AutomationLane> lanes = track?.Automation ?? new List<AutomationLane>();

        // 元に戻すなどで編集中のレーンが消えたら、編集をやめる
        if (_editLane is not null && (track is null || !track.Automation.Contains(_editLane)))
        {
            ResetEdit();
        }

        if (!Lanes.Select(l => l.Lane).SequenceEqual(lanes))
        {
            Lanes.Clear();
            foreach (AutomationLane lane in lanes)
            {
                Lanes.Add(new AutomationLaneItem(this, lane, InfoFor(track!, lane.ParameterId)));
            }
        }
        else
        {
            foreach (AutomationLaneItem item in Lanes)
            {
                item.Refresh();
            }
        }

        IReadOnlyList<AutomationParameterInfo> addable = AddableParameters;
        if (SelectedAddParameter is null || !addable.Any(p => p.Id == SelectedAddParameter.Id))
        {
            SelectedAddParameter = addable.FirstOrDefault();
        }

        OnPropertyChanged(nameof(AddableParameters));
        OnPropertyChanged(nameof(VisibleLanes));
        Invalidate();
    }

    /// <summary>レーンを描き直す。</summary>
    public void Invalidate() => Invalidated?.Invoke(this, EventArgs.Empty);

    private long Snap(double tick)
    {
        long raw = Math.Max(0, (long)Math.Round(tick));
        int grid = _gridTicks();
        return grid > 0 ? Math.Max(0, Quantizer.Round(raw, grid)) : raw;
    }

    private void ApplyStroke()
    {
        var stroke = _stroke.Select(p => new AutomationPoint(p.Key, p.Value)).ToList();
        _editLane!.Points = AutomationCurve.ReplaceRange(_editBefore!, stroke[0].Tick, stroke[^1].Tick, stroke);
    }

    private void ResetEdit()
    {
        _editLane = null;
        _editBefore = null;
        _editMode = EditMode.None;
        _stroke.Clear();
        _moved = false;
    }
}

/// <summary>レーン一覧の1行（名前・表示切替・削除）。</summary>
public sealed class AutomationLaneItem : ObservableObject
{
    private readonly AutomationViewModel _owner;

    /// <summary>作成する。</summary>
    public AutomationLaneItem(AutomationViewModel owner, AutomationLane lane, AutomationParameterInfo info)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        Lane = lane ?? throw new ArgumentNullException(nameof(lane));
        Info = info ?? throw new ArgumentNullException(nameof(info));
    }

    /// <summary>レーン</summary>
    public AutomationLane Lane { get; }

    /// <summary>パラメーターの情報</summary>
    public AutomationParameterInfo Info { get; }

    /// <summary>表示名</summary>
    public string Name => Info.DisplayName;

    /// <summary>点の数</summary>
    public int PointCount => Lane.Points.Count;

    /// <summary>表示するか</summary>
    public bool IsVisible
    {
        get => Lane.IsVisible;
        set
        {
            if (Lane.IsVisible == value)
            {
                return;
            }

            Lane.IsVisible = value;
            OnPropertyChanged();
            _owner.OnVisibilityChanged();
        }
    }

    /// <summary>値を表示用の文字列にする。</summary>
    public string Format(double value) => Info.Format(value);

    /// <summary>表示を更新する。</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);
}
