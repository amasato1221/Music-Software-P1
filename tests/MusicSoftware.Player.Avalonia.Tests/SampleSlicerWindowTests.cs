using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Avalonia;
using MusicSoftware.Player.Avalonia.Controls;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Slicing;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>音の切り出しの窓と波形の部品。</summary>
public sealed class SampleSlicerWindowTests
{
    /// <summary>サンプラーの送り先の偽物</summary>
    private sealed class Target : IAudioImportTarget
    {
        public int Count { get; private set; }

        public void ImportAudioFiles(IReadOnlyList<string> filePaths) => Count++;
    }

    /// <summary>テスト用の部品一式</summary>
    private sealed class Fixture
    {
        public FakeAudioOutput Output { get; } = new();
        public FakeNavigator Navigator { get; } = new();
        public SamplerImportProxy Sampler { get; } = new() { Target = new Target() };
        public Func<Action, Task>? Background { get; set; }

        public SampleSlicerViewModel Create() => new(
            new ModeContext
            {
                Dispatcher = new FakeDispatcher(),
                Dialogs = new FakeDialogs(),
                Settings = new MemorySettingsStore(),
                Logger = new RecordingLogger(),
                Status = new RecordingStatus(),
                Navigator = Navigator,
                AudioOutput = Output,
                AudioInput = null!,
                MidiInput = null!,
                SynthesizerFactory = null!,
                PlaylistSink = null!,
                SamplerImport = Sampler,
            },
            new SampleSlicerOptions
            {
                Stems = [(StemKind.Bass, "bass.wav")],
                SongName = "曲",
                OutputFolder = "/サンプル",
                ReadMono = (_, _) => Bassline(),
                ReadRegion = (_, _, _) => new SliceAudio(new float[400], 44100, 2),
                RunInBackground = action => Background?.Invoke(action) ?? Task.Run(action),
                OpenWrite = _ => new MemoryStream(),
                FileExists = _ => false,
                CreateDirectory = _ => { },
            });
    }

    /// <summary>A2・D3 の2音</summary>
    private static float[] Bassline()
    {
        var audio = new float[44100];
        foreach ((double at, double hz) in new[] { (0.1, 110.0), (0.5, 146.83) })
        {
            for (int i = 0; i < 0.35 * 44100; i++)
            {
                double t = i / 44100.0;
                audio[(int)(at * 44100) + i] += (float)(0.6 * Math.Min(1, t / 0.003) * Math.Sin(2 * Math.PI * hz * t) * Math.Exp(-t * 3));
            }
        }

        return audio;
    }

    private static void WaitUntil(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < limit, "待ちきれませんでした");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    [Fact]
    public void 開くと検出し_一覧と波形を出し_送り終わったら閉じる() => Ui.Run(() =>
    {
        var f = new Fixture();
        using SampleSlicerViewModel vm = f.Create();
        var window = new SampleSlicerWindow(vm);
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        WaitUntil(() => vm.Candidates.Count == 2);
        TestWindow.Flush();

        Assert.Equal(1, window.StemBox.ItemCount);
        Assert.Equal(2, window.CandidateList.ItemCount);
        Assert.Same(vm, window.Waveform.ViewModel);

        // 一覧をダブルクリックすると試聴する
        window.CandidateList.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
        Assert.Single(f.Output.Sources);

        vm.SendCommand.Execute(null);
        WaitUntil(() => closed);
        Assert.Contains("sampler", f.Navigator.Switched);
        Assert.True(f.Output.Sources[0].Handle.Disposed);
    });

    [Fact]
    public void 閉じるボタンで閉じ_処理中なら中止する() => Ui.Run(() =>
    {
        var f = new Fixture();
        var gate = new TaskCompletionSource();
        f.Background = action => gate.Task.ContinueWith(_ => action(), TaskScheduler.Default);
        using SampleSlicerViewModel vm = f.Create();
        var window = new SampleSlicerWindow(vm);
        window.Show();
        TestWindow.Flush();
        Assert.True(vm.IsBusy);

        window.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        gate.SetResult();
        WaitUntil(() => !vm.IsBusy);
        Assert.Equal("音の検出を中止しました。", vm.StatusText);

        // 処理中でなければ中止はしない
        var window2 = new SampleSlicerWindow(vm);
        window2.Show();
        WaitUntil(() => !vm.IsBusy && vm.Candidates.Count == 2);
        window2.Close();
        Assert.Contains("2 個の音を見つけました", vm.StatusText);

        Assert.Throws<ArgumentNullException>(() => new SampleSlicerWindow(null!));
        Assert.NotNull(new SampleSlicerWindow().CloseButton);
        new SampleSlicerWindow().CandidateList.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
    });

    [Fact]
    public void 波形の端をドラッグすると範囲が変わる_端から遠いと変わらない() => Ui.Run(() =>
    {
        var f = new Fixture { Background = action => { action(); return Task.CompletedTask; } };
        using SampleSlicerViewModel vm = f.Create();
        Assert.True(vm.DetectAsync().Result);
        var view = new SliceWaveformView { ViewModel = vm };
        using var w = new TestWindow(view, 400, 120);
        w.Render();
        SliceCandidateViewModel c = vm.SelectedCandidate!;
        double startX = vm.XAt(c.StartSeconds, 400);
        double before = c.StartSeconds;

        // 右ボタンではつかまない
        w.Down(startX, 60, MouseButton.Right);
        w.Move(startX + 30, 60);
        w.Up(startX + 30, 60, MouseButton.Right);
        Assert.Equal(before, c.StartSeconds);

        // 端から遠い所ではつかまない
        w.Down(startX + 60, 60);
        w.Move(startX + 90, 60);
        w.Up(startX + 90, 60);
        Assert.Equal(before, c.StartSeconds);

        w.Down(startX, 60);
        w.Move(startX + 30, 60);
        double moved = c.StartSeconds;
        Assert.True(moved > before);
        w.Up(startX + 30, 60);
        w.Render();

        // 終了の端もつかめる
        double endX = vm.XAt(c.EndSeconds, 400);
        w.Down(endX, 60);
        w.Move(endX - 20, 60);
        w.Up(endX - 20, 60);
        Assert.True(c.EndSeconds < vm.SecondsAt(endX, 400));

        // ドラッグの途中で ViewModel が外れても落ちない
        w.Down(vm.XAt(c.StartSeconds, 400), 60);
        view.ViewModel = null;
        w.Move(startX + 40, 60);
        w.Up(startX + 40, 60);
        Assert.Equal(moved, c.StartSeconds, 6);

        // ViewModel を外すと描くのは背景だけ、変化も追わない
        view.ViewModel = null;
        vm.SetStart(before);
        w.Render();
        w.Down(10, 60);
        w.Move(20, 60);
        w.Up(20, 60);
    });

    [Fact]
    public void 候補がなければ背景だけを描く() => Ui.Run(() =>
    {
        var f = new Fixture();
        using SampleSlicerViewModel vm = f.Create();
        using var w = new TestWindow(new SliceWaveformView { ViewModel = vm }, 200, 80);
        w.Render();
        using var w2 = new TestWindow(new SliceWaveformView(), 200, 80);
        w2.Render();
    });
}

/// <summary>パート分離の窓から音の切り出しの窓を開く。</summary>
public sealed class StemSeparationSlicerWindowTests
{
    private static readonly string StemFolder = Path.Combine(SeparationFixture.SaveFolder, "切り出し");

    [Fact]
    public void 切り出しの窓を開いて閉じたら片付ける_切り出せなければ開かない() => Ui.Run(() =>
    {
        var f = new SeparationFixture();
        foreach (StemKind kind in new[] { StemKind.Drums, StemKind.Bass })
        {
            f.Files[Path.Combine(StemFolder, StemKinds.FileName(kind))] = SeparationFixture.MakeWav(new float[200]);
        }

        f.Dialogs.FolderResult = StemFolder;
        using StemSeparationViewModel vm = f.CreateViewModel();
        var window = new StemSeparationWindow(vm, () => null);
        window.Show();
        TestWindow.Flush();

        // パートがない → 開かない
        Assert.False(window.SliceButton.IsEnabled);
        Assert.True(window.SliceSamplesAsync().IsCompleted);
        Assert.Null(window.SlicerWindow);

        vm.OpenResultCommand.Execute(null);
        TestWindow.Flush();
        Assert.True(window.SliceButton.IsEnabled);
        window.SliceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        SampleSlicerWindow dialog = window.SlicerWindow!;
        Assert.NotNull(dialog);
        Assert.Same(window, dialog.Owner);

        dialog.Close();
        DateTime limit = DateTime.UtcNow.AddSeconds(30);
        while (window.SlicerWindow is not null)
        {
            Assert.True(DateTime.UtcNow < limit);
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }

        window.Close();

        // ViewModel がなければ開かない
        Assert.True(new StemSeparationWindow().SliceSamplesAsync().IsCompleted);
    });
}
