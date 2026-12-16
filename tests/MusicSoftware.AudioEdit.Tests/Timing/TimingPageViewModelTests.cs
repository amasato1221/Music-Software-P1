using MusicSoftware.Audio.Analysis;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.Timing;
using MusicSoftware.Core.Services;

namespace MusicSoftware.AudioEdit.Tests.Timing;

/// <summary>TimingPageViewModel（ページ「タイミング」）のテスト。</summary>
public sealed class TimingPageViewModelTests
{
    private const int Rate = AudioClip.SampleRate;
    private readonly FakeStatus _status = new();

    /// <summary>120 BPM・0.25 秒から始まる打音（8 秒）</summary>
    private static readonly AudioClip Beats120 = TestSignals.ToClip(TestSignals.Clicks(8, TestSignals.Beats(120, 0.25, 8)));

    private TimingPageViewModel Create(Func<Func<TimingAnalysis>, Task<TimingAnalysis>>? runner = null) =>
        new(_status, runner ?? (work => Task.FromResult(work())));

    private TimingPageViewModel CreateLoaded()
    {
        TimingPageViewModel vm = Create();
        vm.Load(Beats120);
        return vm;
    }

    [Fact]
    public void 初期状態()
    {
        TimingPageViewModel vm = Create();
        Assert.Equal("タイミング", vm.Title);
        Assert.False(vm.HasClip);
        Assert.Null(vm.Clip);
        Assert.False(vm.HasPendingEdits);
        Assert.Empty(vm.Markers);
        Assert.Equal("－", vm.DetectedText);
        Assert.Equal(120, vm.Bpm);
        Assert.Equal("1/16", vm.SelectedGrid.Name);
        Assert.Equal(4, vm.GridChoices.Count);
        Assert.False(vm.HalveTempoCommand.CanExecute(null));
        Assert.False(vm.RedetectCommand.CanExecute(null));
        Assert.False(vm.QuantizeCommand.CanExecute(null));
        Assert.False(vm.RemoveSelectedCommand.CanExecute(null));
        Assert.False(vm.ResetAllCommand.CanExecute(null));
        Assert.False(vm.MatchTempoCommand.CanExecute(null));
        Assert.False(vm.ShowAllCommand.CanExecute(null));
        Assert.Throws<ArgumentNullException>(() => new TimingPageViewModel(null!));
    }

    [Fact]
    public void 読み込むとテンポと打点を検出する()
    {
        TimingPageViewModel vm = CreateLoaded();
        Assert.True(vm.HasClip);
        Assert.Same(Beats120, vm.Clip);
        Assert.InRange(vm.Bpm, 119, 121);
        Assert.InRange(vm.FirstBeatSeconds, 0.22, 0.28);
        Assert.Equal(vm.Bpm, vm.TargetBpm);
        Assert.Equal(16, vm.Markers.Count);
        Assert.False(vm.IsAnalyzing);
        Assert.StartsWith("1", vm.DetectedText, StringComparison.Ordinal);
        Assert.Contains("BPM", vm.DetectedText);
        Assert.Contains(_status.Messages, m => m.StartsWith("テンポ", StringComparison.Ordinal));
        Assert.Equal("打点 16 個（動かした 0・選択 0）", vm.MarkerSummary);
        Assert.Equal(0, vm.ViewStart);
        Assert.Equal(Beats120.FrameCount, vm.ViewEnd);
        Assert.False(vm.HasPendingEdits);
    }

    [Fact]
    public void 閉じると空になる()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.Load(null);
        Assert.False(vm.HasClip);
        Assert.Empty(vm.Markers);
        Assert.Null(vm.AnalysisTask);
        Assert.Equal(0, vm.ViewEnd);
    }

    [Fact]
    public async Task 解析中の表示_終わる前に別の音になったら結果を捨てる()
    {
        var gates = new List<TaskCompletionSource<TimingAnalysis>>();
        var works = new List<Func<TimingAnalysis>>();
        TimingPageViewModel vm = Create(work =>
        {
            var tcs = new TaskCompletionSource<TimingAnalysis>();
            gates.Add(tcs);
            works.Add(work);
            return tcs.Task;
        });
        vm.Load(Beats120);
        Assert.True(vm.IsAnalyzing);
        Assert.Equal("解析中…", vm.DetectedText);

        AudioClip other = TestSignals.ToClip(TestSignals.Clicks(4, TestSignals.Beats(100, 0.1, 4)));
        vm.Load(other);

        // 古い方の結果が後から届いても使わない
        gates[0].SetResult(works[0]());
        await Task.Yield();
        Assert.Empty(vm.Markers);

        gates[1].SetResult(works[1]());
        await vm.AnalysisTask!;
        Assert.InRange(vm.Bpm, 99, 101);
    }

    [Fact]
    public async Task 解析に失敗したらステータスに出す()
    {
        TimingPageViewModel vm = Create(_ => Task.FromException<TimingAnalysis>(new InvalidOperationException("壊れた")));
        vm.Load(Beats120);
        await vm.AnalysisTask!;
        Assert.Contains("タイミングを解析できませんでした", _status.Messages);   // 見分けられない失敗は元の文を出さない
        Assert.False(vm.IsAnalyzing);
        Assert.Empty(vm.Markers);
        Assert.Equal("－", vm.DetectedText);
    }

    [Fact]
    public async Task 既定の実行方法はTaskRun()
    {
        var vm = new TimingPageViewModel(_status);
        vm.Load(Beats120);
        await vm.AnalysisTask!.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(16, vm.Markers.Count);
    }

    [Fact]
    public void テンポを半分_倍_範囲に収め_検出値に戻す()
    {
        TimingPageViewModel vm = CreateLoaded();
        double detected = vm.Bpm;
        vm.HalveTempoCommand.Execute(null);
        Assert.Equal(detected / 2, vm.Bpm, 6);
        vm.DoubleTempoCommand.Execute(null);
        vm.DoubleTempoCommand.Execute(null);
        Assert.Equal(detected * 2, vm.Bpm, 6);
        vm.DoubleTempoCommand.Execute(null);
        Assert.Equal(TimingPageViewModel.MaxTempo, vm.Bpm);
        vm.Bpm = 1;
        Assert.Equal(TimingPageViewModel.MinTempo, vm.Bpm);

        vm.Bpm = 1; // 同じ（下限）なら何もしない
        vm.FirstBeatSeconds = -3;
        Assert.Equal(0, vm.FirstBeatSeconds);
        vm.FirstBeatSeconds = 0;
        vm.FirstBeatSeconds = 0.4;
        Assert.Equal(new BeatGrid(20, 0.4), vm.Grid);

        vm.RedetectCommand.Execute(null);
        Assert.Equal(detected, vm.Bpm, 6);
        Assert.InRange(vm.FirstBeatSeconds, 0.22, 0.28);
    }

    [Fact]
    public void 感度を変えると検出し直し_動かした印は戻る()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.MoveMarker(3, vm.Markers[3].TargetFrame + 1000);
        Assert.True(vm.HasPendingEdits);
        vm.Sensitivity = 5;
        Assert.Equal(1, vm.Sensitivity);
        Assert.False(vm.HasPendingEdits);
        vm.Sensitivity = 1; // 同じなら何もしない
        Assert.Equal(16, vm.Markers.Count);
    }

    [Fact]
    public void 感度は音がなくても変えられる()
    {
        TimingPageViewModel vm = Create();
        vm.Sensitivity = 0.2;
        Assert.Equal(0.2, vm.Sensitivity);
        Assert.Empty(vm.Markers);
    }

    [Fact]
    public void 印を選ぶ_足す_外す_範囲外は無視()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.SelectMarker(2, additive: false);
        Assert.Equal(new[] { 2 }, vm.SelectedIndices);
        vm.SelectMarker(4, additive: true);
        Assert.Equal(new[] { 2, 4 }, vm.SelectedIndices.OrderBy(i => i));
        vm.SelectMarker(2, additive: true);
        Assert.Equal(new[] { 4 }, vm.SelectedIndices);
        vm.SelectMarker(7, additive: false);
        Assert.Equal(new[] { 7 }, vm.SelectedIndices);
        vm.SelectMarker(-1, false);
        vm.SelectMarker(99, false);
        Assert.Equal(new[] { 7 }, vm.SelectedIndices);
        Assert.True(vm.RemoveSelectedCommand.CanExecute(null));

        vm.ClearSelection();
        Assert.Empty(vm.SelectedIndices);
        vm.ClearSelection(); // 選んでいなければ何もしない
        Assert.Empty(vm.SelectedIndices);
    }

    [Fact]
    public void 印を動かす_前後で止まる_音や印がなければ何もしない()
    {
        TimingPageViewModel vm = CreateLoaded();
        int source = vm.Markers[5].SourceFrame;
        Assert.Equal(source + 2400, vm.MoveMarker(5, source + 2400));
        Assert.True(vm.Markers[5].IsMoved);
        Assert.True(vm.HasPendingEdits);
        Assert.True(vm.ResetAllCommand.CanExecute(null));

        // 次の印を越えられない
        int next = vm.Markers[6].TargetFrame;
        Assert.Equal(next - TimingMath.MinGapFrames, vm.MoveMarker(5, next + 10000));

        // 同じ位置なら変化なし
        Assert.Equal(next - TimingMath.MinGapFrames, vm.MoveMarker(5, next + 10000));

        Assert.Equal(-1, vm.MoveMarker(-1, 0));
        Assert.Equal(-1, vm.MoveMarker(99, 0));
        Assert.Equal(-1, Create().MoveMarker(0, 0));
    }

    [Fact]
    public void 選んだ印を少しずつ動かす_前へも後ろへも()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.SelectMarker(3, false);
        vm.SelectMarker(4, true);
        int a = vm.Markers[3].TargetFrame;
        int b = vm.Markers[4].TargetFrame;
        vm.NudgeSelected(10);
        Assert.Equal(a + 480, vm.Markers[3].TargetFrame);
        Assert.Equal(b + 480, vm.Markers[4].TargetFrame);
        vm.NudgeSelected(-20);
        Assert.Equal(a - 480, vm.Markers[3].TargetFrame);
        Assert.Equal(b - 480, vm.Markers[4].TargetFrame);
    }

    [Fact]
    public void 選んだ印を元に戻す_消す()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.MoveMarker(1, vm.Markers[1].SourceFrame + 1000);
        vm.MoveMarker(2, vm.Markers[2].SourceFrame + 1000);
        vm.SelectMarker(1, false);
        vm.ResetSelectedCommand.Execute(null);
        Assert.False(vm.Markers[1].IsMoved);
        Assert.True(vm.Markers[2].IsMoved);

        vm.RemoveSelectedCommand.Execute(null);
        Assert.Equal(15, vm.Markers.Count);
        Assert.Empty(vm.SelectedIndices);
    }

    [Fact]
    public void 印を足す_近すぎる_端_音なしは足さない()
    {
        TimingPageViewModel vm = CreateLoaded();
        int first = vm.Markers[0].SourceFrame;
        int second = vm.Markers[1].SourceFrame;
        vm.SelectMarker(3, false);

        // 1つ目と2つ目の間
        int index = vm.AddMarker((first + second) / 2);
        Assert.Equal(1, index);
        Assert.Equal(17, vm.Markers.Count);
        Assert.False(vm.Markers[1].IsMoved);
        Assert.Equal(new[] { 1, 4 }, vm.SelectedIndices.OrderBy(i => i)); // 後ろの選択はずれる

        // 先頭の印より前、最後の印より後ろ
        Assert.Equal(0, vm.AddMarker(TimingPageViewModel.MinAddGapFrames));
        int last = vm.AddMarker(Beats120.FrameCount - TimingPageViewModel.MinAddGapFrames);
        Assert.Equal(vm.Markers.Count - 1, last);

        // 前・後ろの印（元の位置）に近すぎる
        Assert.Equal(-1, vm.AddMarker(vm.Markers[3].SourceFrame + 10));
        Assert.Equal(-1, vm.AddMarker(vm.Markers[3].SourceFrame - 10));
        Assert.Contains("近くに印があるため足せません", _status.Messages);

        // 端に近すぎる・音なし
        Assert.Equal(-1, vm.AddMarker(TimingPageViewModel.MinAddGapFrames - 1));
        Assert.Equal(-1, vm.AddMarker(Beats120.FrameCount - TimingPageViewModel.MinAddGapFrames + 1));
        Assert.Equal(-1, Create().AddMarker(10000));
    }

    [Fact]
    public void 印を足す_動かした先に近すぎても足さない()
    {
        TimingPageViewModel vm = CreateLoaded();
        int s3 = vm.Markers[3].SourceFrame;
        int s4 = vm.Markers[4].SourceFrame;
        int mid = (s3 + s4) / 2;

        // 4つ目を真ん中の少し後ろへ動かす → 元の位置は遠いが、動かした先が近い
        vm.MoveMarker(4, mid + 100);
        Assert.Equal(-1, vm.AddMarker(mid));

        // 3つ目を真ん中の少し前へ動かす → 前の印の動かした先が近い
        vm.MoveMarker(4, s4);
        vm.MoveMarker(3, mid - 100);
        Assert.Equal(-1, vm.AddMarker(mid));
    }

    [Fact]
    public void 印がないときの足し方()
    {
        TimingPageViewModel vm = Create();
        vm.Load(TestClips.Constant(Rate, 0f));
        Assert.Empty(vm.Markers);
        Assert.Equal(0, vm.AddMarker(Rate / 2));
        Assert.Single(vm.Markers);
    }

    [Fact]
    public void クオンタイズ_全部と選んだ印()
    {
        // 少しずれた演奏（120 BPM、ずれ ±20ms）
        double[] times = { 0.25, 0.77, 1.23, 1.78, 2.25, 2.73, 3.26, 3.74 };
        TimingPageViewModel vm = Create();
        vm.Load(TestSignals.ToClip(TestSignals.Clicks(4.5, times)));
        vm.Bpm = 120;
        vm.FirstBeatSeconds = 0.25;
        vm.SelectedGrid = vm.GridChoices[1];
        vm.SelectedGrid = null!; // null は無視
        vm.SelectedGrid = vm.GridChoices[1]; // 同じなら何もしない
        Assert.Equal("1/8", vm.SelectedGrid.Name);
        vm.Triplet = true;
        Assert.True(vm.Triplet);
        vm.Triplet = true; // 同じなら何もしない
        vm.Triplet = false;
        vm.StrengthPercent = 150;
        Assert.Equal(100, vm.StrengthPercent);

        vm.SelectMarker(1, false);
        vm.QuantizeCommand.Execute(null);
        Assert.True(vm.Markers[1].IsMoved);
        Assert.False(vm.Markers[3].IsMoved);
        Assert.Contains("選んだ打点をクオンタイズしました", _status.Messages);

        vm.ClearSelection();
        vm.QuantizeCommand.Execute(null);
        Assert.Contains("全部の打点をクオンタイズしました", _status.Messages);
        foreach (TimingMarker m in vm.Markers)
        {
            double t = m.TargetFrame / (double)Rate;
            double offBeat = (t - 0.25) / 0.25;
            Assert.Equal(Math.Round(offBeat), offBeat, 2);
        }

        // 作った音でも打点がグリッドの上に来る
        AudioClip result = vm.CreateRenderer()(vm.Clip!);
        IReadOnlyList<int> onsets = OnsetEnvelope.Compute(result.ToMono(), Rate).PickOnsets(0.5);
        Assert.Equal(times.Length, onsets.Count);
        for (int i = 0; i < onsets.Count; i++)
        {
            Assert.InRange(onsets[i] / (double)Rate - (0.25 + i * 0.5), -0.02, 0.02);
        }
    }

    [Fact]
    public void 伸縮_長さを変える_テンポに合わせる_範囲を超えたら知らせる()
    {
        TimingPageViewModel vm = CreateLoaded();
        vm.Bpm = 120;
        vm.LengthPercent = 300;
        Assert.Equal(200, vm.LengthPercent);
        vm.LengthPercent = 250; // 上限のままなら何もしない
        Assert.Equal(60, vm.ResultBpm, 6);
        Assert.True(vm.HasPendingEdits);

        vm.TargetBpm = 100;
        vm.MatchTempoCommand.Execute(null);
        Assert.Equal(120.0, vm.LengthPercent, 6);
        Assert.Equal(100, vm.ResultBpm, 6);

        vm.TargetBpm = 500;
        Assert.Equal(TimingPageViewModel.MaxTempo, vm.TargetBpm);
        vm.MatchTempoCommand.Execute(null);
        Assert.Equal(TimingPageViewModel.MinLengthPercent, vm.LengthPercent);
        Assert.Contains(_status.Messages, m => m.StartsWith("長さは 50～200%", StringComparison.Ordinal));

        vm.TargetBpm = 30;
        vm.MatchTempoCommand.Execute(null);
        Assert.Equal(TimingPageViewModel.MaxLengthPercent, vm.LengthPercent);

        // 作った音の長さ
        AudioClip result = vm.CreateRenderer()(vm.Clip!);
        Assert.Equal(Beats120.FrameCount * 2, result.FrameCount);

        vm.ResetAllCommand.Execute(null);
        Assert.Equal(100, vm.LengthPercent);
        Assert.False(vm.HasPendingEdits);
    }

    [Fact]
    public void 編集がなければ元の音をそのまま返す()
    {
        TimingPageViewModel vm = CreateLoaded();
        Assert.Same(Beats120, vm.CreateRenderer()(Beats120));
    }

    [Fact]
    public void 表示範囲の拡大縮小_移動_全体表示()
    {
        TimingPageViewModel vm = CreateLoaded();
        int total = Beats120.FrameCount;

        // 真ん中を中心に半分の幅へ
        vm.Zoom(total / 2, 0.5);
        Assert.Equal(total / 4, vm.ViewStart);
        Assert.Equal(total / 4 * 3, vm.ViewEnd);

        // 最小の幅より狭くならない
        vm.Zoom(total / 2, 0.0001);
        Assert.Equal(TimingPageViewModel.MinViewFrames, vm.ViewEnd - vm.ViewStart);

        // 移動は端で止まる
        vm.Pan(-total);
        Assert.Equal(0, vm.ViewStart);
        vm.Pan(total * 2);
        Assert.Equal(total, vm.ViewEnd);

        // 全体より広くならない。中心が範囲外でも収める
        vm.Zoom(-100, 1000);
        Assert.Equal(0, vm.ViewStart);
        Assert.Equal(total, vm.ViewEnd);

        vm.Zoom(total / 2, 0.5);
        vm.ShowAllCommand.Execute(null);
        Assert.Equal(total, vm.ViewEnd);

        // 倍率が 0 以下・音なしは何もしない
        vm.Zoom(0, 0);
        Assert.Equal(total, vm.ViewEnd);
        TimingPageViewModel empty = Create();
        empty.Zoom(0, 0.5);
        empty.Pan(100);
        Assert.Equal(0, empty.ViewEnd);
    }

    [Fact]
    public void 短い音は全体まで_長さ0の音は何もしない()
    {
        TimingPageViewModel vm = Create();
        vm.Load(TestClips.Constant(1000, 0f)); // 最小の幅より短い
        vm.Zoom(500, 0.5);
        Assert.Equal(0, vm.ViewStart);
        Assert.Equal(1000, vm.ViewEnd);

        vm.Load(AudioClip.Silence(0));
        vm.Zoom(0, 2);
        vm.Pan(10);
        Assert.Equal(0, vm.ViewStart);
        Assert.Equal(0, vm.ViewEnd);
    }
}
