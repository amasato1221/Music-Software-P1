using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.Tests.AudioTracks;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests.TimeChanges;

/// <summary>テンポ・拍子の変化点の編集・ダイアログ・タップテンポ・画面とのつなぎのテスト（Issue #164、U-TC-40〜）。</summary>
public sealed class TimeChangeEditingTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    private SequencerProject Project => Vm.Document.Project;

    private UndoHistory History => Vm.Document.History;

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    // ───────── ダイアログの入力の検査 ─────────

    [Theory]
    //          小節  テンポを変える  BPM  拍子を変える 分子 分母  エラー
    [InlineData(0, false, 120, false, 4, 4, null)] // 1 小節目は印に関わらず両方を見る（正しい）
    [InlineData(0, false, 10, false, 4, 4, "テンポ")] // 1 小節目：テンポ範囲外
    [InlineData(0, false, 120, false, 0, 4, "拍子")] // 1 小節目：分子範囲外
    [InlineData(2, false, 10, false, 0, 3, null)] // 変えない項目の値は見ない
    [InlineData(2, true, 10, false, 4, 4, "テンポ")] // テンポを変える：下限より下
    [InlineData(2, true, 301, false, 4, 4, "テンポ")] // 上限より上
    [InlineData(2, true, double.NaN, false, 4, 4, "テンポ")] // 数でない
    [InlineData(2, true, 20, true, 33, 4, "拍子")] // テンポ正しい・分子上限より上
    [InlineData(2, false, 0, true, 1, 3, "拍子")] // 分母が使えない
    [InlineData(2, true, 300, true, 32, 16, null)] // 境界の値は正しい
    public void U_TC_40_ダイアログの入力の検査(long bar, bool changeTempo, double bpm, bool changeMeter, int num, int den, string? error)
    {
        var d = new TimeChangeDialogViewModel { BarIndex = bar, ChangeTempo = changeTempo, Bpm = bpm, ChangeMeter = changeMeter, Numerator = num, Denominator = den };
        if (error is null)
        {
            Assert.Null(d.Error);
        }
        else
        {
            Assert.Contains(error, d.Error);
        }

        Assert.Equal(bar == 0, d.IsFirstBar);
        Assert.Contains(bar == 0 ? "1 小節目（曲の最初）" : $"{bar + 1} 小節目から", d.Title);
        Assert.Equal(new[] { 2, 4, 8, 16 }, TimeChangeDialogViewModel.Denominators);
    }

    // ───────── 変化点の編集 ─────────

    [Fact]
    public void U_TC_41_ダイアログの初期値は今の値_変化点があれば印が付く()
    {
        Assert.Throws<ArgumentNullException>(() => new TimeChangesViewModel(null!));
        Project.TempoChanges.Add(new TempoChange(3840, 90));
        Project.MeterChanges.Add(new MeterChange(3, 3, 4));
        TimeChangeDialogViewModel first = Vm.TimeChanges.CreateDialog(-5);
        Assert.Equal((0L, true, 120.0, true, 4, 4), (first.BarIndex, first.ChangeTempo, first.Bpm, first.ChangeMeter, first.Numerator, first.Denominator));
        TimeChangeDialogViewModel bar3 = Vm.TimeChanges.CreateDialog(3840 + 10);
        Assert.Equal((2L, true, 90.0, false, 4, 4), (bar3.BarIndex, bar3.ChangeTempo, bar3.Bpm, bar3.ChangeMeter, bar3.Numerator, bar3.Denominator));
        TimeChangeDialogViewModel bar4 = Vm.TimeChanges.CreateDialog(5760);
        Assert.Equal((3L, false, 90.0, true, 3, 4), (bar4.BarIndex, bar4.ChangeTempo, bar4.Bpm, bar4.ChangeMeter, bar4.Numerator, bar4.Denominator));
    }

    [Fact]
    public void U_TC_42_小節の頭に変化点を置き_元に戻せる()
    {
        int changed = 0;
        Vm.TimeChanges.Changed += (_, _) => changed++;
        TimeChangeDialogViewModel d = Vm.TimeChanges.CreateDialog(1920 + 100);
        d.ChangeTempo = true;
        d.Bpm = 90;
        d.ChangeMeter = true;
        d.Numerator = 3;
        Assert.True(Vm.TimeChanges.Apply(d));
        Assert.Equal(1, changed);
        Assert.Equal(new[] { (1920L, 90.0) }, Project.TempoChanges.Select(t => (t.Tick, t.Bpm)));
        Assert.Equal(new[] { (1, 3, 4) }, Project.MeterChanges.Select(m => (m.BarIndex, m.Numerator, m.Denominator)));
        Assert.Equal(new[] { "テンポ・拍子の変化点の変更" }, History.UndoNames);
        Assert.Equal(90, Vm.Clock.TempoMap.TempoAt(2000)); // 再生にも反映

        Assert.True(History.Undo());
        Assert.Empty(Project.TempoChanges);
        Assert.Empty(Project.MeterChanges);
        Assert.Equal(2, changed);
        Assert.True(History.Redo());
        Assert.Single(Project.TempoChanges);
    }

    [Fact]
    public void U_TC_43_印を外すとその小節の変化点を消す_前と同じ値は置かない_変わらなければ積まない()
    {
        Project.TempoChanges.Add(new TempoChange(1920, 90));
        Project.MeterChanges.Add(new MeterChange(1, 3, 4));
        TimeChangeDialogViewModel d = Vm.TimeChanges.CreateDialog(1920);
        d.ChangeTempo = false;
        d.ChangeMeter = false;
        Assert.True(Vm.TimeChanges.Apply(d));
        Assert.False(Project.HasTimeChanges);

        // 前の値と同じなら置かない → 何も変わらないので積まない
        TimeChangeDialogViewModel same = Vm.TimeChanges.CreateDialog(1920);
        same.ChangeTempo = true;
        same.Bpm = 120;
        Assert.False(Vm.TimeChanges.Apply(same));
        Assert.Empty(Project.TempoChanges);
        Assert.Single(History.UndoNames);
    }

    [Fact]
    public void U_TC_43b_変化を知らせる先がなくても反映と元に戻すができる()
    {
        var doc = new SequencerDocument();
        var editor = new TimeChangesViewModel(doc);
        TimeChangeDialogViewModel d = editor.CreateDialog(1920);
        d.ChangeTempo = true;
        d.Bpm = 80;
        Assert.True(editor.Apply(d));
        Assert.True(doc.History.Undo());
        Assert.Empty(doc.Project.TempoChanges);
    }

    [Fact]
    public void U_TC_44_1小節目は曲の最初のテンポと拍子を直す_正しくない入力は反映しない()
    {
        TimeChangeDialogViewModel d = Vm.TimeChanges.CreateDialog(0);
        d.Bpm = 95.555;
        d.Numerator = 6;
        d.Denominator = 8;
        Assert.True(Vm.TimeChanges.Apply(d));
        Assert.Equal((95.56, 6, 8), (Project.Tempo, Project.Numerator, Project.Denominator));
        Assert.Equal("テンポ・拍子の変更", History.UndoNames[0]);

        d.Bpm = 5;
        Assert.False(Vm.TimeChanges.Apply(d));
        Assert.Throws<ArgumentNullException>(() => Vm.TimeChanges.Apply(null!));
    }

    [Fact]
    public void U_TC_45_小節の変化点を消す_1小節目と変化点のない小節は何もしない()
    {
        Project.TempoChanges.Add(new TempoChange(3840, 90));
        Project.MeterChanges.Add(new MeterChange(2, 3, 4));
        Assert.False(Vm.TimeChanges.HasChangeAt(0));
        Assert.False(Vm.TimeChanges.HasChangeAt(1920));
        Assert.True(Vm.TimeChanges.HasChangeAt(3840 + 5));
        Assert.False(Vm.TimeChanges.RemoveAt(0));
        Assert.False(Vm.TimeChanges.RemoveAt(1920));
        Assert.True(Vm.TimeChanges.RemoveAt(3840 + 5));
        Assert.False(Project.HasTimeChanges);
        Assert.Equal("テンポ・拍子の変化点の削除", History.UndoNames[0]);

        // テンポだけ・拍子だけの小節もある
        Project.MeterChanges.Add(new MeterChange(2, 3, 4));
        Assert.True(Vm.TimeChanges.HasChangeAt(3840));
        Project.MeterChanges.Clear();
        Project.TempoChanges.Add(new TempoChange(3840, 90));
        Assert.True(Vm.TimeChanges.HasChangeAt(3840));
    }

    [Fact]
    public void U_TC_46_ルーラーの印は範囲の変化点を位置の順に_同じ位置はテンポが先()
    {
        Project.TempoChanges.Add(new TempoChange(3840, 90.5));
        Project.TempoChanges.Add(new TempoChange(9999, 100));
        Project.MeterChanges.Add(new MeterChange(2, 3, 4));
        Project.MeterChanges.Add(new MeterChange(1, 2, 4));
        IReadOnlyList<TimeMark> marks = Vm.TimeChanges.Marks(0, 5000);
        Assert.Equal(new[] { new TimeMark(1920, "2/4", false), new TimeMark(2880, "3/4", false), new TimeMark(3840, "♩=90.5", true) }, marks);
        Assert.Throws<ArgumentNullException>(() => TimeChangesViewModel.MarksOf(null!, 0, 1));
        Assert.Equal(new[] { "♩=100" }, Vm.TimeChanges.Marks(5000, 20000).Select(m => m.Label)); // 範囲より前の変化点は出さない
        Project.MeterChanges.Clear();
        Project.MeterChanges.Add(new MeterChange(2, 3, 4));
        Assert.Equal(new[] { true, false }, Vm.TimeChanges.Marks(3840, 3840).Select(m => m.IsTempo));
    }

    // ───────── 画面とのつなぎ ─────────

    [Fact]
    public void U_TC_47_ダイアログを開いて反映する_画面がない_キャンセル_入力が正しくないときは反映しない()
    {
        Assert.False(Vm.EditTimeChangesAt(1920)); // 画面がない
        Vm.TimeChangeDialogHandler = _ => false;
        Assert.False(Vm.EditTimeChangesAt(1920)); // キャンセル
        Vm.TimeChangeDialogHandler = d =>
        {
            d.ChangeTempo = true;
            d.Bpm = 5;
            return true;
        };
        Assert.False(Vm.EditTimeChangesAt(1920)); // 正しくない
        Assert.Contains("テンポは", _env.Status.Messages[^1]);
        var names = new List<string?>();
        Vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        Vm.TimeChangeDialogHandler = d =>
        {
            d.ChangeTempo = true;
            d.Bpm = 150;
            return true;
        };
        Assert.True(Vm.EditTimeChangesAt(1920));
        Assert.Equal(150, Project.TempoChanges[0].Bpm);
        Assert.Contains(nameof(Vm.Tempo), names);
        Assert.Contains(nameof(Vm.Numerator), names);
    }

    [Fact]
    public void U_TC_48_ルーラーの右クリックメニュー()
    {
        IReadOnlyList<PianoRollMenuItem> menu = Vm.RulerMenu(-10);
        Assert.Equal(new[] { "この小節のテンポ・拍子を変える…", "この小節の変化をなくす" }, menu.Take(2).Select(m => m.Header));
        Assert.Equal(new[] { false, false }, menu.Take(2).Select(m => m.IsEnabled)); // 画面なし・変化点なし
        Vm.TimeChangeDialogHandler = d =>
        {
            d.ChangeMeter = true;
            d.Numerator = 5;
            return true;
        };
        menu = Vm.RulerMenu(1920);
        Assert.True(menu[0].IsEnabled);
        menu[0].Click!();
        Assert.Single(Project.MeterChanges);
        menu = Vm.RulerMenu(1920);
        Assert.True(menu[1].IsEnabled);
        menu[1].Click!();
        Assert.Empty(Project.MeterChanges);
    }

    [Fact]
    public void U_TC_49_カウントインは始める位置の直前の小節の長さ()
    {
        TimeChangeDialogViewModel d = Vm.TimeChanges.CreateDialog(1920);
        d.ChangeMeter = true;
        d.Numerator = 3;
        Assert.True(Vm.TimeChanges.Apply(d)); // 履歴に積むと再生の時計にも取り込む
        Assert.Equal(1920, Vm.CountInTicks(0));
        Assert.Equal(1920, Vm.CountInTicks(1920)); // 2 小節目から始める → 1 小節目（4/4）
        Assert.Equal(1440, Vm.CountInTicks(3360)); // 3 小節目から → 2 小節目（3/4）
    }

    // ───────── タップテンポ ─────────

    [Fact]
    public void U_TC_50_タップは4回目からテンポを決める_あいたら数え直す()
    {
        var tap = new TapTempo();
        Assert.Null(tap.Tap(TimeSpan.FromSeconds(10)));
        Assert.Null(tap.Tap(TimeSpan.FromSeconds(10.5)));
        Assert.Null(tap.Tap(TimeSpan.FromSeconds(11)));
        Assert.Equal(120, tap.Tap(TimeSpan.FromSeconds(11.5))!.Value, 6);
        Assert.Equal(4, tap.Count);

        // 2 秒以上あいたら数え直す
        Assert.Null(tap.Tap(TimeSpan.FromSeconds(13.5)));
        Assert.Equal(1, tap.Count);

        // 時計が戻ったときも数え直す
        Assert.Null(tap.Tap(TimeSpan.FromSeconds(1)));
        Assert.Equal(1, tap.Count);
        tap.Reset();
        Assert.Equal(0, tap.Count);
    }

    [Fact]
    public void U_TC_51_タップの平均は直近8回分()
    {
        var tap = new TapTempo();
        double t = 0;
        for (int i = 0; i < 8; i++)
        {
            tap.Tap(TimeSpan.FromSeconds(t));
            t += 1; // 60 BPM
        }

        double? bpm = null;
        for (int i = 0; i < 8; i++)
        {
            bpm = tap.Tap(TimeSpan.FromSeconds(t));
            t += 0.5; // 120 BPM に変える
        }

        Assert.Equal(TapTempo.MaxTaps, tap.Count);
        Assert.Equal(120, bpm!.Value, 6);
    }

    [Fact]
    public void U_TC_52_タップボタンで曲の最初のテンポを決める()
    {
        double now = 0;
        Vm.TapClock = () => TimeSpan.FromSeconds(now);
        Assert.False(Vm.TapTempoNow());
        Assert.Contains("あと 3 回", _env.Status.Messages[^1]);
        foreach (double at in new[] { 0.4, 0.8 })
        {
            now = at;
            Vm.TapTempoCommand.Execute(null);
        }

        now = 1.2;
        Assert.True(Vm.TapTempoNow());
        Assert.Equal(150, Vm.Tempo);
        Assert.Contains("150", _env.Status.Messages[^1]);
        Assert.Equal(150, Vm.Clock.Tempo);
    }

    // ───────── ほかの機能とのつなぎ ─────────

    [Fact]
    public void U_TC_52b_MIDI読み込みで変化を直したら注意として知らせる()
    {
        var c = new NAudio.Midi.MidiEventCollection(1, 480);
        c.AddTrack();
        c.AddEvent(new NAudio.Midi.TempoEvent(100000, 0), 0); // 600 BPM → 300
        c.AddEvent(new NAudio.Midi.MetaEvent(NAudio.Midi.MetaEventType.EndTrack, 0, 100), 0);
        c.PrepareForExport();
        string path = _dir.File("fast.mid");
        NAudio.Midi.MidiFile.Export(path, c);
        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        Assert.True(Vm.ImportMidi());
        Assert.Contains("テンポ・拍子の変化を 1 か所直しました", _env.Status.Messages[^1]);
        Assert.Equal(SequencerProject.MaxTempo, Vm.Tempo);
    }

    [Fact]
    public void U_TC_53_楽譜は小節ごとの拍子で分け_変わる小節に拍子記号を書く()
    {
        Project.MeterChanges.Add(new MeterChange(1, 3, 4));
        SequencerTrack track = Project.Tracks[0];
        track.Notes.Add(new NoteEvent(1920, 1440, 60, 100)); // 2 小節目（3/4）の全部
        ScoreDocument doc = ScoreBuilder.Build(Project, track);
        Assert.Equal((4, 4), (doc.Numerator, doc.Denominator));
        ScoreMeasure m0 = doc.Measures[0];
        ScoreMeasure m1 = doc.Measures[1];
        ScoreMeasure m2 = doc.Measures[2];
        Assert.Equal((0L, 1920L, 4, 4, false), (m0.StartTick, m0.EndTick, m0.Numerator, m0.Denominator, m0.ShowsTimeSignature));
        Assert.Equal((1920L, 3360L, 3, 4, true), (m1.StartTick, m1.EndTick, m1.Numerator, m1.Denominator, m1.ShowsTimeSignature));
        Assert.False(m2.ShowsTimeSignature);
        Assert.Equal(1440, m1.Staves[0].Sum(e => e.Duration.Ticks));
        Assert.True(doc.Measures.Count >= 3);

        // 拍子記号の分だけ小節を広げる
        Assert.Equal(0, ScoreLayout.MeterWidth(m0, 10));
        Assert.Equal(20, ScoreLayout.MeterWidth(m1, 10));
        ScoreLayout layout = ScoreLayout.Compute(doc, new ScoreLayoutOptions(2000, ScoreView.Score));
        MeasureLayout second = layout.Systems[0].Measures[1];
        Assert.True(second.XOf(1920) > second.X + 20); // 最初の音は拍子記号より右
    }

    [Fact]
    public void U_TC_54_書き出しのループ範囲の表示は拍子の変化点から数える()
    {
        Project.MeterChanges.Add(new MeterChange(1, 3, 4));
        Project.Loop = new LoopRange { Enabled = true, StartTick = 1920 + 480, EndTick = 1920 + 1440 };
        Assert.Equal("2.2～3.1", ExportSongInfo.LoopText(Project));
    }

    [Fact]
    public void U_TC_55_ステップ入力のページは小節の換算で数える()
    {
        Project.Tracks[0].StepNote = 36;
        Project.MeterChanges.Add(new MeterChange(1, 3, 4));
        StepSequencerViewModel steps = Vm.Steps;
        steps.BarsShown = 1;
        Assert.Equal(16, steps.StepsPerBar);
        steps.PageStartBar = 1;
        Assert.Equal(1920, steps.RangeStartTick);
        Assert.Equal(1920 + 1440, steps.RangeEndTick);
        Assert.Equal(12, steps.StepsPerBar);
        Assert.Equal(12, steps.StepCount);
        Assert.Equal(4, steps.StepsPerBeat);
    }

    [Fact]
    public void U_TC_56_音声クリップの分割は変化点を含めた秒で分ける()
    {
        Project.TempoChanges.Add(new TempoChange(960, 240));
        string wav = AudioTrackTestData.WriteWav(_dir.File("a.wav"), 2);
        AudioTrackAddResult r = Vm.AddAudioTracks(new[] { new AudioTrackSource("", wav, 0) });
        Assert.Equal(1, r.Added);
        SequencerTrack track = Vm.Document.SelectedTrack!;
        Assert.True(Vm.AudioClipEditor.SplitAt(1440)); // 1 秒（960）+ 0.25 秒（480）
        Assert.Equal(2, track.Clips.Count);
        Assert.Equal(1.25, track.Clips[0].DurationSeconds, 6);
        Assert.Equal(1.25, track.Clips[1].OffsetSeconds, 6);
        Assert.Equal(1440, track.Clips[1].StartTick);
    }
}
