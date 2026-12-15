using MusicSoftware.Audio.Analysis;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.Timing;
using MusicSoftware.Core.Editing;

namespace MusicSoftware.AudioEdit.Tests.Timing;

/// <summary>タイミングページの1手ずつの元に戻す（Issue #171）のテスト。</summary>
public sealed class TimingUndoTests
{
    private const int Rate = AudioClip.SampleRate;
    private static readonly AudioClip Beats120 = TestSignals.ToClip(TestSignals.Clicks(8, TestSignals.Beats(120, 0.25, 8)));
    private static readonly AudioClip Beats100 = TestSignals.ToClip(TestSignals.Clicks(6, TestSignals.Beats(100, 0.3, 6)));
    private readonly FakeStatus _status = new();
    private readonly UndoHistory _history = new() { MergeWindow = TimeSpan.Zero };

    private TimingPageViewModel CreateLoaded(AudioClip? clip = null)
    {
        var vm = new TimingPageViewModel(_status, work => Task.FromResult(work())) { History = _history };
        vm.Load(clip ?? Beats120);
        return vm;
    }

    [Fact]
    public void 読み込みと解析は積まない()
    {
        TimingPageViewModel vm = CreateLoaded();
        Assert.Same(_history, vm.History);
        Assert.Equal(16, vm.Markers.Count);
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public void 印を動かして元に戻す_やり直す()
    {
        TimingPageViewModel vm = CreateLoaded();
        int source = vm.Markers[2].SourceFrame;
        vm.MoveMarker(2, source + 1000);
        Assert.Equal("打点の移動", _history.UndoName);
        Assert.True(vm.HasPendingEdits);

        _history.Undo();
        Assert.Equal(source, vm.Markers[2].TargetFrame);
        Assert.False(vm.HasPendingEdits);
        _history.Redo();
        Assert.Equal(source + 1000, vm.Markers[2].TargetFrame);
    }

    [Fact]
    public void 動かなかった移動は積まない()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.MoveMarker(2, vm.Markers[2].TargetFrame);
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public void ドラッグは離したときに1手()
    {
        TimingPageViewModel vm = CreateLoaded();
        int source = vm.Markers[3].SourceFrame;
        vm.BeginMarkerDrag();
        vm.MoveMarker(3, source + 100);
        vm.MoveMarker(3, source + 200);
        vm.MoveMarker(3, source + 300);
        Assert.False(_history.CanUndo);
        vm.EndMarkerDrag();
        Assert.Equal(new[] { "打点の移動" }, _history.UndoNames);

        _history.Undo();
        Assert.Equal(source, vm.Markers[3].TargetFrame);
    }

    [Fact]
    public void 少し動かすは続けて押すと1手()
    {
        TimingPageViewModel vm = CreateLoaded();
        _history.MergeWindow = TimeSpan.FromMinutes(1);
        vm.SelectMarker(4, additive: false);
        vm.SelectMarker(5, additive: true);
        int a = vm.Markers[4].TargetFrame;
        int b = vm.Markers[5].TargetFrame;
        vm.NudgeSelected(5);
        vm.NudgeSelected(5);
        Assert.Equal(new[] { "打点を少し動かす" }, _history.UndoNames);
        _history.Undo();
        Assert.Equal(a, vm.Markers[4].TargetFrame);
        Assert.Equal(b, vm.Markers[5].TargetFrame);
        // 選んだまま（印の数が同じ）
        Assert.Equal(2, vm.SelectedIndices.Count);
    }

    [Fact]
    public void 追加と削除を元に戻すと印の数が戻り選択は外れる()
    {
        TimingPageViewModel vm = CreateLoaded();
        int mid = (vm.Markers[0].SourceFrame + vm.Markers[1].SourceFrame) / 2;
        Assert.Equal(1, vm.AddMarker(mid));
        Assert.Equal("打点の追加", _history.UndoName);
        Assert.Equal(17, vm.Markers.Count);
        _history.Undo();
        Assert.Equal(16, vm.Markers.Count);
        Assert.Empty(vm.SelectedIndices);

        vm.SelectMarker(0, additive: false);
        vm.RemoveSelectedCommand.Execute(null);
        Assert.Equal("打点の削除", _history.UndoName);
        Assert.Equal(15, vm.Markers.Count);
        _history.Undo();
        Assert.Equal(16, vm.Markers.Count);
    }

    [Fact]
    public void クオンタイズと戻すボタンも1手ずつ()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.MoveMarker(1, vm.Markers[1].SourceFrame + 2000);
        vm.MoveMarker(6, vm.Markers[6].SourceFrame + 2000);
        vm.QuantizeCommand.Execute(null);
        Assert.Equal("クオンタイズ", _history.UndoName);
        _history.Undo();
        Assert.Equal(vm.Markers[1].SourceFrame + 2000, vm.Markers[1].TargetFrame);

        vm.SelectMarker(1, additive: false);
        vm.ResetSelectedCommand.Execute(null);
        Assert.Equal("選んだ打点を元の位置に", _history.UndoName);
        Assert.False(vm.Markers[1].IsMoved);
        _history.Undo();
        Assert.True(vm.Markers[1].IsMoved);

        vm.LengthPercent = 150;
        vm.ResetAllCommand.Execute(null);
        Assert.Equal("タイミングをすべて元に戻す", _history.UndoName);
        Assert.False(vm.HasPendingEdits);
        _history.Undo();
        Assert.Equal(150, vm.LengthPercent);
        Assert.True(vm.Markers[6].IsMoved);
    }

    [Fact]
    public void 動いていない印のクオンタイズは積まない()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.StrengthPercent = 0;   // 強さ 0 なら動かない
        vm.QuantizeCommand.Execute(null);
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public void 長さ_テンポ_最初の拍_感度を戻す()
    {
        TimingPageViewModel vm = CreateLoaded();
        double bpm = vm.Bpm;
        double first = vm.FirstBeatSeconds;

        vm.LengthPercent = 80;
        Assert.Equal("長さの変更", _history.UndoName);
        vm.Bpm = 90;
        Assert.Equal("テンポの変更", _history.UndoName);
        vm.FirstBeatSeconds = 1;
        Assert.Equal("最初の拍の変更", _history.UndoName);
        vm.Sensitivity = 0.1;
        Assert.Equal("感度の変更", _history.UndoName);

        _history.Undo();
        Assert.Equal(0.5, vm.Sensitivity);
        Assert.Equal(16, vm.Markers.Count);
        _history.Undo();
        Assert.Equal(first, vm.FirstBeatSeconds);
        _history.Undo();
        Assert.Equal(bpm, vm.Bpm);
        Assert.Equal(bpm * 100 / 80, vm.ResultBpm, 6);
        _history.Undo();
        Assert.Equal(100, vm.LengthPercent);
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public void 検出したテンポに戻すは1手()
    {
        TimingPageViewModel vm = CreateLoaded();
        double bpm = vm.Bpm;
        vm.Bpm = 90;
        vm.FirstBeatSeconds = 1;
        vm.RedetectCommand.Execute(null);
        Assert.Equal("検出したテンポに戻す", _history.UndoName);
        Assert.Equal(bpm, vm.Bpm);
        _history.Undo();
        Assert.Equal(90, vm.Bpm);
        Assert.Equal(1, vm.FirstBeatSeconds);
    }

    [Fact]
    public void 設定の変更は積まない()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.SelectedGrid = vm.GridChoices[0];
        vm.Triplet = true;
        vm.StrengthPercent = 50;
        vm.TargetBpm = 100;
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public void 写しに戻す_同じ音()
    {
        TimingPageViewModel vm = CreateLoaded();
        object snapshot = vm.CaptureSnapshot();
        vm.MoveMarker(0, vm.Markers[0].SourceFrame + 500);
        vm.Zoom(Rate, 0.5);
        int viewStart = vm.ViewStart;
        vm.RestoreSnapshot(snapshot);
        Assert.False(vm.HasPendingEdits);
        Assert.Equal(viewStart, vm.ViewStart);   // 同じ音なら表示範囲はそのまま
        Assert.Null(vm.AnalysisTask);            // 解析し直さない
        Assert.Equal(new[] { "打点の移動" }, _history.UndoNames);   // 写しに戻すこと自体は積まない
    }

    [Fact]
    public void 写しに戻す_別の音では表示範囲と選択を戻す()
    {
        TimingPageViewModel vm = CreateLoaded();
        object snapshot = vm.CaptureSnapshot();
        vm.Load(Beats100);
        vm.SelectMarker(0, additive: false);
        vm.Zoom(Rate, 0.5);
        vm.RestoreSnapshot(snapshot);
        Assert.Same(Beats120, vm.Clip);
        Assert.Empty(vm.SelectedIndices);
        Assert.Equal(0, vm.ViewStart);
        Assert.Equal(Beats120.FrameCount, vm.ViewEnd);
        Assert.Equal(16, vm.Markers.Count);
    }

    [Fact]
    public void 写しが解析の途中なら解析し直す()
    {
        var pending = new TaskCompletionSource<TimingAnalysis>();
        bool hold = true;
        var vm = new TimingPageViewModel(_status, work => hold ? pending.Task : Task.FromResult(work())) { History = _history };
        vm.Load(Beats120);
        Assert.True(vm.IsAnalyzing);
        object analyzing = vm.CaptureSnapshot();

        // 解析中に写しへ戻すと、前の解析の結果は捨てる
        hold = false;
        vm.RestoreSnapshot(analyzing);
        Assert.NotNull(vm.AnalysisTask);
        Assert.Equal(16, vm.Markers.Count);
        Assert.False(vm.IsAnalyzing);

        pending.SetResult(new TimingAnalysis(OnsetEnvelope.Compute(new float[Rate], Rate), new TempoEstimate(60, 0, 0)));
        Assert.Equal(16, vm.Markers.Count);   // 古い解析の結果で上書きしない
        Assert.False(vm.IsAnalyzing);
    }

    [Fact]
    public void 写しでないものは無視する()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.MoveMarker(0, vm.Markers[0].SourceFrame + 500);
        vm.RestoreSnapshot("ちがう");
        Assert.True(vm.HasPendingEdits);
    }

    [Fact]
    public void 音を閉じた写しに戻す()
    {
        var vm = new TimingPageViewModel(_status, work => Task.FromResult(work())) { History = _history };
        object empty = vm.CaptureSnapshot();
        vm.Load(Beats120);
        vm.RestoreSnapshot(empty);
        Assert.False(vm.HasClip);
        Assert.Null(vm.AnalysisTask);
        Assert.Equal(0, vm.ViewEnd);
    }

    /// <summary>写しの比べ方（各項目がちがえば別、すべて同じなら同じ。複数条件網羅は仕様書 3.x の表）。</summary>
    [Fact]
    public void 写しの比べ方()
    {
        var analysis = new TimingAnalysis(OnsetEnvelope.Compute(new float[Rate], Rate), new TempoEstimate(120, 0, 1));
        TimingMarker[] markers = { new(10, 10) };
        var baseState = new TimingState(Beats120, analysis, markers, 100, 120, 0, 0.5);
        Assert.True(baseState.Equals(new TimingState(Beats120, analysis, new[] { new TimingMarker(10, 10) }, 100, 120, 0, 0.5)));
        Assert.Equal(baseState.GetHashCode(), (baseState with { Markers = markers.ToArray() }).GetHashCode());
        Assert.False(baseState.Equals(null));
        Assert.False(baseState.Equals(baseState with { Clip = Beats100 }));
        Assert.False(baseState.Equals(baseState with { Analysis = null }));
        Assert.False(baseState.Equals(baseState with { Markers = new[] { new TimingMarker(10, 11) } }));
        Assert.False(baseState.Equals(baseState with { LengthPercent = 90 }));
        Assert.False(baseState.Equals(baseState with { Bpm = 90 }));
        Assert.False(baseState.Equals(baseState with { FirstBeatSeconds = 1 }));
        Assert.False(baseState.Equals(baseState with { Sensitivity = 0.1 }));
    }
}
