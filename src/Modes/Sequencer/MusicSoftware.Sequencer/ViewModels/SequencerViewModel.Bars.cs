using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>小節の挿入・削除・くり返し・区間の写しと貼り付け、マーカー（Issue #163）。</summary>
public sealed partial class SequencerViewModel
{
    private BarBlock? _barClipboard;
    private RelayCommand? _insertBarsCommand;
    private RelayCommand? _deleteBarsCommand;
    private RelayCommand? _repeatBarsCommand;
    private RelayCommand? _cutBarsCommand;
    private RelayCommand? _copyBarsCommand;
    private RelayCommand? _pasteBarsCommand;

    /// <summary>
    /// マーカーの名前を入れてもらう処理（画面側が入れる。引数は最初に入れておく名前、キャンセルなら null を返す）。
    /// null なら名前を聞かずに最初の名前のまま置く
    /// </summary>
    public Func<string, string?>? MarkerNameHandler { get; set; }

    /// <summary>小節の操作の対象の区間（ループ範囲を小節の頭にそろえたもの。範囲がなければ null）</summary>
    public BarSection? BarSection => BarEditing.SectionFromLoop(Document.Project);

    /// <summary>対象の区間の表し方（編集メニュー・アレンジのボタンの横に出す）</summary>
    public string BarSectionText => BarSection is { } section ? $"対象：{section.Text}（ループ範囲）" : "対象：ループ範囲がありません";

    /// <summary>区間を写してあるか（貼り付けられるか）</summary>
    public bool HasBarClipboard => _barClipboard is not null;

    /// <summary>マーカー（位置の順）</summary>
    public IReadOnlyList<SongMarker> Markers => Document.Project.Markers;

    /// <summary>「空の小節を入れる」</summary>
    public RelayCommand InsertBarsCommand => _insertBarsCommand ??= new RelayCommand(() => InsertBars());

    /// <summary>「区間を消して詰める」</summary>
    public RelayCommand DeleteBarsCommand => _deleteBarsCommand ??= new RelayCommand(() => DeleteBars());

    /// <summary>「区間を後ろへくり返す」</summary>
    public RelayCommand RepeatBarsCommand => _repeatBarsCommand ??= new RelayCommand(() => RepeatBars());

    /// <summary>「区間を切り取り」</summary>
    public RelayCommand CutBarsCommand => _cutBarsCommand ??= new RelayCommand(() => CutBars());

    /// <summary>「区間をコピー」</summary>
    public RelayCommand CopyBarsCommand => _copyBarsCommand ??= new RelayCommand(() => CopyBars());

    /// <summary>「区間を貼り付け」（再生位置の小節へ）</summary>
    public RelayCommand PasteBarsCommand => _pasteBarsCommand ??= new RelayCommand(() => PasteBars());

    /// <summary>区間と同じ長さの空の小節を、区間の頭に入れる。区間がなければ何もしない。</summary>
    /// <returns>入れたら true</returns>
    public bool InsertBars() => EditSection((section, project) =>
    {
        BarEditing.InsertEmpty(project, section);
        return $"{section.Text}の前に空の小節を {section.Bars} 小節入れました。";
    }, "空の小節を入れる");

    /// <summary>区間を消して後ろを詰める。区間がなければ何もしない。</summary>
    /// <returns>消したら true</returns>
    public bool DeleteBars() => EditSection((section, project) =>
    {
        BarEditing.Delete(project, section);
        return $"{section.Text}を消して詰めました。";
    }, "小節を消して詰める");

    /// <summary>区間をすぐ後ろにもう一度入れる。区間がなければ何もしない。</summary>
    /// <returns>入れたら true</returns>
    public bool RepeatBars() => EditSection((section, project) =>
    {
        BarEditing.Repeat(project, section);
        return $"{section.Text}を後ろにくり返しました。";
    }, "小節をくり返す");

    /// <summary>区間を全トラック分写す（曲は変えない）。区間がなければ何もしない。</summary>
    /// <returns>写したら true</returns>
    public bool CopyBars()
    {
        if (BarSection is not { } section)
        {
            ReportNoSection();
            return false;
        }

        _barClipboard = BarEditing.Copy(Document.Project, section);
        OnPropertyChanged(nameof(HasBarClipboard));
        _context.Status.Report($"{section.Text}をコピーしました（「区間を貼り付け」で再生位置の小節へ入れます）。");
        return true;
    }

    /// <summary>区間を全トラック分写してから消して詰める。区間がなければ何もしない。</summary>
    /// <returns>切り取ったら true</returns>
    public bool CutBars()
    {
        if (BarSection is not { } section)
        {
            ReportNoSection();
            return false;
        }

        _barClipboard = BarEditing.Copy(Document.Project, section);
        OnPropertyChanged(nameof(HasBarClipboard));
        return EditTimeline("小節の切り取り", project =>
        {
            BarEditing.Delete(project, section);
            return $"{section.Text}を切り取りました。";
        });
    }

    /// <summary>写した区間を再生位置の小節の頭に入れる（後ろはずれる）。写していなければ何もしない。</summary>
    /// <returns>入れたら true</returns>
    public bool PasteBars()
    {
        if (_barClipboard is not { } block)
        {
            _context.Status.Report("先に「区間をコピー」か「区間を切り取り」をしてください。");
            return false;
        }

        long bar = Document.Project.BuildTimeline().BarIndexAt(PositionTick);
        return EditTimeline("小節の貼り付け", project =>
        {
            BarEditing.Insert(project, bar, block);
            return $"{bar + 1} 小節目に {block.Bars} 小節を貼り付けました。";
        });
    }

    /// <summary>
    /// 位置の小節にマーカーを置く（名前を聞く。その小節にもうあれば名前を変える）。
    /// </summary>
    /// <returns>置いたら true</returns>
    public bool AddMarkerAt(long tick)
    {
        if (MarkerAt(tick) is not null)
        {
            return RenameMarkerAt(tick);
        }

        long at = Document.Project.BuildTimeline().FloorToBar(Math.Max(0, tick));
        string? name = AskMarkerName($"マーカー {Document.Project.Markers.Count + 1}");
        if (name is null)
        {
            return false;
        }

        return EditTimeline("マーカーの追加", project =>
        {
            project.Markers.Add(new SongMarker(at, name));
            IO.ProjectSerializer.NormalizeMarkers(project);
            return $"マーカー「{name}」を置きました。";
        });
    }

    /// <summary>位置の小節のマーカーの名前を変える（名前を聞く）。</summary>
    /// <returns>変えたら true</returns>
    public bool RenameMarkerAt(long tick)
    {
        if (MarkerAt(tick) is not { } marker || AskMarkerName(marker.Name) is not { } name || name == marker.Name)
        {
            return false;
        }

        return EditTimeline("マーカー名の変更", _ =>
        {
            marker.Name = name;
            return $"マーカーの名前を「{name}」にしました。";
        });
    }

    /// <summary>位置の小節のマーカーを消す。</summary>
    /// <returns>消したら true</returns>
    public bool RemoveMarkerAt(long tick)
    {
        if (MarkerAt(tick) is not { } marker)
        {
            return false;
        }

        return EditTimeline("マーカーの削除", project =>
        {
            project.Markers.Remove(marker);
            return $"マーカー「{marker.Name}」を消しました。";
        });
    }

    /// <summary>位置を含む小節にあるマーカー（なければ null）。</summary>
    public SongMarker? MarkerAt(long tick)
    {
        BarTimeline timeline = Document.Project.BuildTimeline();
        long bar = timeline.BarIndexAt(Math.Max(0, tick));
        long start = timeline.BarStart(bar);
        long end = timeline.BarStart(bar + 1);
        return Document.Project.Markers.Find(m => m.Tick >= start && m.Tick < end);
    }

    /// <summary>再生位置をマーカーへ動かす。</summary>
    public void JumpToMarker(SongMarker marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        Seek(marker.Tick);
        Arrange.FollowPlayhead(marker.Tick);
        _context.Status.Report($"マーカー「{marker.Name}」へ移動しました。");
    }

    /// <summary>
    /// 位置をはさむマーカーとマーカーの間をループ範囲にする（アレンジのマーカーの帯をクリックしたとき）。区間がなければ何もしない。
    /// </summary>
    /// <returns>ループ範囲を変えたら true</returns>
    public bool SelectSectionAt(long tick)
    {
        if (BarEditing.SectionBetweenMarkers(Document.Project, tick) is not { } section)
        {
            return false;
        }

        BarTimeline timeline = Document.Project.BuildTimeline();
        LoopRange loop = Document.Project.Loop;
        var before = (loop.StartTick, loop.EndTick, loop.Enabled);
        var after = (timeline.BarStart(section.StartBar), timeline.BarStart(section.EndBar), true);
        ApplyLoop(after);
        Document.History.RecordChange("ループ範囲の設定", before, after, ApplyLoop);
        OnPropertyChanged(nameof(LoopEnabled));
        OnBarsChanged();
        _context.Status.Report($"{section.Text}をループ範囲にしました。");
        return true;
    }

    /// <summary>「マーカー ▾」のメニュー（マーカーへ移動。なければ使い方の案内だけ）。</summary>
    public IReadOnlyList<PianoRollMenuItem> MarkerMenu()
    {
        if (Markers.Count == 0)
        {
            return new[] { new PianoRollMenuItem("マーカーはありません（ルーラーを右クリックして置く）", null, null, Array.Empty<PianoRollMenuItem>(), IsEnabled: false) };
        }

        BarTimeline timeline = Document.Project.BuildTimeline();
        return Markers
            .Select(m => new PianoRollMenuItem($"{m.Name}（{timeline.BarIndexAt(m.Tick) + 1} 小節目）", null, () => JumpToMarker(m), Array.Empty<PianoRollMenuItem>()))
            .ToList();
    }

    /// <summary>小節の操作のメニュー項目（ルーラーの右クリックの「小節」の中身）。</summary>
    public IReadOnlyList<PianoRollMenuItem> BarMenu()
    {
        bool hasSection = BarSection is not null;
        var none = Array.Empty<PianoRollMenuItem>();
        return new[]
        {
            new PianoRollMenuItem(BarSectionText, null, null, none, IsEnabled: false),
            PianoRollMenuItem.Separator,
            new PianoRollMenuItem("空の小節を入れる", null, () => InsertBars(), none, hasSection),
            new PianoRollMenuItem("区間を消して詰める", null, () => DeleteBars(), none, hasSection),
            new PianoRollMenuItem("区間を後ろへくり返す", null, () => RepeatBars(), none, hasSection),
            PianoRollMenuItem.Separator,
            new PianoRollMenuItem("区間を切り取り", null, () => CutBars(), none, hasSection),
            new PianoRollMenuItem("区間をコピー", null, () => CopyBars(), none, hasSection),
            new PianoRollMenuItem("区間を貼り付け（再生位置の小節へ）", null, () => PasteBars(), none, HasBarClipboard),
        };
    }

    /// <summary>ルーラーの右クリックのマーカーの項目（その小節にマーカーがあれば名前の変更・削除、なければ追加）。</summary>
    private IEnumerable<PianoRollMenuItem> MarkerMenuItems(long tick)
    {
        var none = Array.Empty<PianoRollMenuItem>();
        if (MarkerAt(tick) is { } marker)
        {
            return new[]
            {
                new PianoRollMenuItem($"マーカー「{marker.Name}」の名前を変える…", null, () => RenameMarkerAt(tick), none),
                new PianoRollMenuItem($"マーカー「{marker.Name}」を消す", null, () => RemoveMarkerAt(tick), none),
            };
        }

        return new[] { new PianoRollMenuItem("この小節にマーカーを置く…", null, () => AddMarkerAt(tick), none) };
    }

    /// <summary>名前を聞いて直す（聞く処理がなければ最初の名前のまま）。キャンセル・空なら null。</summary>
    private string? AskMarkerName(string defaultName) =>
        SongMarker.CleanName(MarkerNameHandler is null ? defaultName : MarkerNameHandler(defaultName));

    private void ReportNoSection() =>
        _context.Status.Report("ループ範囲がありません。ルーラーを Shift+ドラッグするか、アレンジのマーカーの帯をクリックして区間を決めてください。");

    /// <summary>対象の区間に操作をかける（区間がなければ案内だけ）。</summary>
    private bool EditSection(Func<BarSection, SequencerProject, string> edit, string name)
    {
        if (BarSection is not { } section)
        {
            ReportNoSection();
            return false;
        }

        return EditTimeline(name, project => edit(section, project));
    }

    /// <summary>曲の時間に沿った中身を変え、1 つの操作として履歴に積む（元に戻すと全部戻る）。</summary>
    /// <param name="name">操作の名前</param>
    /// <param name="edit">変える処理（ステータスバーに出す文を返す）</param>
    private bool EditTimeline(string name, Func<SequencerProject, string> edit)
    {
        SequencerProject project = Document.Project;
        TimelineSnapshot before = TimelineSnapshot.Capture(project);
        string message = edit(project);
        TimelineSnapshot after = TimelineSnapshot.Capture(project);
        PianoRoll.ClearSelection();
        AudioClipEditor.ClearSelection();
        Document.History.RecordChange(name, before, after, state =>
        {
            state.Restore(Document.Project);
            OnBarsChanged();
        });
        OnBarsChanged();
        _context.Status.Report(message);
        return true;
    }

    /// <summary>小節の操作・マーカーで曲が変わった（元に戻したときも）。拍子・テンポ・ループの表示と画面を直す。</summary>
    private void OnBarsChanged()
    {
        OnTimeChangesChanged();
        OnPropertyChanged(nameof(LoopEnabled));
        OnPropertyChanged(nameof(BarSection));
        OnPropertyChanged(nameof(BarSectionText));
        OnPropertyChanged(nameof(Markers));
        MarkersChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>マーカーかループ範囲が変わった（ルーラーを描き直すため）</summary>
    public event EventHandler? MarkersChanged;
}
