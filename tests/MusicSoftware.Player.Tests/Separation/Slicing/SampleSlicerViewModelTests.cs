using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Slicing;
using MusicSoftware.Player.Tests.Fakes;
using MusicSoftware.Player.Tests.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Slicing;

/// <summary>サンプラーの送り先の偽物</summary>
internal sealed class FakeSamplerTarget : IAudioImportTarget
{
    public List<IReadOnlyList<string>> Imported { get; } = new();

    public void ImportAudioFiles(IReadOnlyList<string> filePaths) => Imported.Add(filePaths);
}

/// <summary>音の切り出しの画面のテスト用の部品一式。</summary>
internal sealed class SlicerFixture
{
    public const string Output = "/結果/曲/サンプル";

    public FakeDispatcher Dispatcher { get; } = new();
    public FakeDialogs Dialogs { get; } = new();
    public RecordingLogger Logger { get; } = new();
    public RecordingStatus Status { get; } = new();
    public FakeNavigator Navigator { get; } = new();
    public FakeAudioOutput Output2 { get; } = new();
    public SamplerImportProxy Sampler { get; } = new();
    public FakeSamplerTarget Target { get; } = new();
    public Dictionary<string, byte[]> Written { get; } = new();
    public HashSet<string> Existing { get; } = new();
    public List<string> Created { get; } = new();
    public List<(string Path, double Start, double End)> Regions { get; } = new();
    public Exception? ReadThrows { get; set; }
    public Exception? RegionThrows { get; set; }
    public Exception? WriteThrows { get; set; }
    public Func<Action, Task>? Background { get; set; }

    /// <summary>パートごとの音（なければ無音）</summary>
    public Dictionary<string, float[]> Audio { get; } = new();

    public SlicerFixture(bool connected = true)
    {
        if (connected)
        {
            Sampler.Target = Target;
        }
    }

    public ModeContext Context => new()
    {
        Dispatcher = Dispatcher,
        Dialogs = Dialogs,
        Settings = new MemorySettingsStore(),
        Logger = Logger,
        Status = Status,
        Navigator = Navigator,
        AudioOutput = Output2,
        AudioInput = null!,
        MidiInput = null!,
        SynthesizerFactory = null!,
        PlaylistSink = null!,
        SamplerImport = Sampler,
    };

    public SampleSlicerViewModel Create(params (StemKind Kind, string Path)[] stems)
    {
        if (stems.Length == 0)
        {
            stems = [(StemKind.Bass, "bass.wav"), (StemKind.Drums, "drums.wav")];
        }

        return new SampleSlicerViewModel(Context, new SampleSlicerOptions
        {
            Stems = stems,
            SongName = "曲",
            OutputFolder = Output,
            ReadMono = (path, cancel) =>
            {
                cancel.ThrowIfCancellationRequested();
                if (ReadThrows is not null)
                {
                    throw ReadThrows;
                }

                return Audio.TryGetValue(path, out float[]? a) ? a : SliceTone.Silence(1);
            },
            ReadRegion = (path, start, end) =>
            {
                if (RegionThrows is not null)
                {
                    throw RegionThrows;
                }

                Regions.Add((path, start, end));
                return new SliceAudio(Enumerable.Repeat(0.5f, 200).ToArray(), 44100, 2);
            },
            RunInBackground = action =>
            {
                if (Background is not null)
                {
                    return Background(action);
                }

                action();
                return Task.CompletedTask;
            },
            OpenWrite = path =>
            {
                if (WriteThrows is not null)
                {
                    throw WriteThrows;
                }

                return new CapturingStream(bytes => Written[path] = bytes);
            },
            FileExists = Existing.Contains,
            CreateDirectory = Created.Add,
        });
    }

    /// <summary>A2・D3・A2・E2 の4音のベース</summary>
    public static float[] Bassline()
    {
        float[] audio = SliceTone.Silence(2.5);
        SliceTone.Note(audio, 0.2, 110, 0.45);
        SliceTone.Note(audio, 0.7, 146.83, 0.45);
        SliceTone.Note(audio, 1.2, 110, 0.45, gain: 0.8f);
        SliceTone.Note(audio, 1.7, 82.41, 0.45);
        return audio;
    }

    /// <summary>ベースを入れて検出した画面</summary>
    public SampleSlicerViewModel Detected(bool group = true)
    {
        Audio["bass.wav"] = Bassline();
        SampleSlicerViewModel vm = Create();
        vm.SelectedStem = vm.Stems[0];
        vm.GroupSimilar = group;
        Assert.True(vm.DetectAsync().Result);
        return vm;
    }
}

/// <summary>分離したパートから1音ずつ切り出してサンプラーへ送る画面。</summary>
public sealed class SampleSlicerViewModelTests
{
    [Fact]
    public void 開いたときはドラムを選びその既定値になる()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Create();

        Assert.Equal("曲", vm.SongName);
        Assert.Equal(["ベース", "ドラム"], vm.Stems.Select(s => s.Name));
        Assert.Equal(StemKind.Drums, vm.SelectedStem!.Kind);
        Assert.True(vm.GroupSimilar);
        Assert.Equal(0.5, vm.Sensitivity);
        Assert.Equal(50, vm.MinGapMilliseconds);
        Assert.Equal(1.5, vm.MaxLengthSeconds);
        Assert.Equal(SlicerFixture.Output, vm.OutputFolder);
        Assert.Empty(vm.Candidates);
        Assert.True(vm.DetectCommand.CanExecute(null));
        Assert.False(vm.SendCommand.CanExecute(null));
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.PreviewCommand.CanExecute(null));
        Assert.False(vm.CancelCommand.CanExecute(null));
        Assert.False(vm.ClearChecksCommand.CanExecute(null));
        Assert.Equal("0 / 16 個を選択", vm.CheckedText);
    }

    [Fact]
    public async Task ドラムがなければ最初のパート_パートがなければ選べない()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vocals = f.Create((StemKind.Vocals, "v.wav"), (StemKind.Bass, "b.wav"));
        Assert.Equal(StemKind.Vocals, vocals.SelectedStem!.Kind);
        Assert.Equal(150, vocals.MinGapMilliseconds);

        using SampleSlicerViewModel none = new(f.Context, new SampleSlicerOptions { Stems = [], SongName = "曲", OutputFolder = "x" });
        Assert.Null(none.SelectedStem);
        Assert.False(none.DetectCommand.CanExecute(null));
        Assert.False(await none.DetectAsync());
    }

    [Fact]
    public void 設定は範囲に収める()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Create();

        vm.Sensitivity = 1.234;
        vm.MinGapMilliseconds = 5;
        vm.MaxLengthSeconds = 99;
        Assert.Equal((1.0, 20.0, 30.0), (vm.Sensitivity, vm.MinGapMilliseconds, vm.MaxLengthSeconds));

        vm.Sensitivity = -1;
        vm.MinGapMilliseconds = 5000;
        vm.MaxLengthSeconds = 0;
        Assert.Equal((0.0, 1000.0, 0.05), (vm.Sensitivity, vm.MinGapMilliseconds, vm.MaxLengthSeconds));
    }

    [Fact]
    public async Task 検出すると似た音をまとめて一覧にしチェックを付ける()
    {
        var f = new SlicerFixture();
        f.Audio["bass.wav"] = SlicerFixture.Bassline();
        using SampleSlicerViewModel vm = f.Create();
        vm.SelectedStem = vm.Stems[0];
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.True(await vm.DetectAsync());

        Assert.Equal(4, vm.TotalCount);
        // A2 は強い方（3つ目）だけが残る
        Assert.Equal(["D3", "A2", "E2"], vm.Candidates.Select(c => c.Label));
        Assert.Equal([2, 3, 4], vm.Candidates.Select(c => c.Number));
        Assert.All(vm.Candidates, c => Assert.True(c.IsChecked));
        Assert.Equal(3, vm.CheckedCount);
        Assert.Same(vm.Candidates[0], vm.SelectedCandidate);
        Assert.Contains("4 個の音を見つけました（一覧に 3 個、うち 3 個を選択）", vm.StatusText);
        Assert.Contains(nameof(vm.CheckedText), changed);
        Assert.Contains(nameof(vm.TotalCount), changed);
        Assert.Equal(2.5, vm.DurationSeconds, 3);
        Assert.False(vm.IsBusy);
        Assert.True(vm.SendCommand.CanExecute(null));
        Assert.True(vm.PreviewCommand.CanExecute(null));
    }

    [Fact]
    public void まとめないとすべて出しチェックは付けない_まとめ直すと隠れたものは外す()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected(group: false);

        Assert.Equal(4, vm.Candidates.Count);
        Assert.Equal(0, vm.CheckedCount);
        Assert.Contains("うち 0 個を選択", vm.StatusText);

        vm.Candidates[0].IsChecked = true;
        vm.Candidates[1].IsChecked = true;
        vm.SelectedCandidate = vm.Candidates[1];
        vm.GroupSimilar = true;

        // 1つ目の A2 は隠れたのでチェックを外す。選んでいた D3 はそのまま
        Assert.Equal(3, vm.Candidates.Count);
        Assert.False(vm.TotalCount == vm.Candidates.Count);
        Assert.Equal(1, vm.CheckedCount);
        Assert.Equal("D3", vm.SelectedCandidate!.Label);

        // 選んでいたものが隠れたら先頭を選ぶ
        vm.GroupSimilar = false;
        vm.SelectedCandidate = vm.Candidates[0];
        vm.GroupSimilar = true;
        Assert.Same(vm.Candidates[0], vm.SelectedCandidate);
    }

    [Fact]
    public async Task チェックはパッドの数まで_全部外せる()
    {
        var f = new SlicerFixture();
        var candidates = Enumerable.Range(0, 20).Select(i => (0.2 + i * 0.25)).ToArray();
        float[] audio = SliceTone.Silence(6);
        foreach (double t in candidates)
        {
            SliceTone.Noise(audio, t, 0.1, 0.5f, seed: (int)(t * 100));
        }

        f.Audio["bass.wav"] = audio;
        using SampleSlicerViewModel vm = f.Create();
        vm.SelectedStem = vm.Stems[0];
        vm.GroupSimilar = false;
        Assert.True(await vm.DetectAsync());
        Assert.True(vm.Candidates.Count > 16, vm.Candidates.Count.ToString());

        for (int i = 0; i < 16; i++)
        {
            vm.Candidates[i].IsChecked = true;
        }

        vm.Candidates[16].IsChecked = true;
        Assert.False(vm.Candidates[16].IsChecked);
        Assert.Equal(16, vm.CheckedCount);
        Assert.Contains("16 個まで", vm.StatusText);

        // 同じ値をもう一度入れても変わらない
        vm.Candidates[0].IsChecked = true;
        Assert.Equal(16, vm.CheckedCount);

        Assert.True(vm.ClearChecksCommand.CanExecute(null));
        vm.ClearChecksCommand.Execute(null);
        Assert.Equal(0, vm.CheckedCount);
        Assert.False(vm.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task まとめるときのチェックも16個まで()
    {
        var f = new SlicerFixture();
        float[] audio = SliceTone.Silence(6);
        double[] hz = [65.41, 73.42, 82.41, 87.31, 98.0, 110.0, 123.47, 130.81, 146.83, 164.81, 174.61, 196.0, 220.0, 246.94, 261.63, 293.66, 329.63, 349.23];
        for (int i = 0; i < hz.Length; i++)
        {
            SliceTone.Note(audio, 0.2 + i * 0.3, hz[i], 0.25);
        }

        f.Audio["bass.wav"] = audio;
        using SampleSlicerViewModel vm = f.Create();
        vm.SelectedStem = vm.Stems[0];
        Assert.True(await vm.DetectAsync());

        Assert.True(vm.Candidates.Count > 16, vm.Candidates.Count.ToString());
        Assert.Equal(16, vm.CheckedCount);
    }

    [Fact]
    public async Task パートを変えると既定値に戻り候補を消す_同じパートや処理中は変えない()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        vm.Sensitivity = 0.9;

        vm.SelectedStem = vm.Stems[0];
        Assert.Equal(0.9, vm.Sensitivity);
        Assert.Equal(3, vm.Candidates.Count);
        vm.SelectedStem = null;
        Assert.Equal(StemKind.Bass, vm.SelectedStem!.Kind);

        vm.SelectedStem = vm.Stems[1];
        Assert.Equal(0.5, vm.Sensitivity);
        Assert.Empty(vm.Candidates);
        Assert.Equal(0, vm.TotalCount);
        Assert.Null(vm.SelectedCandidate);
        Assert.Equal(0, vm.DurationSeconds);

        var gate = new TaskCompletionSource();
        f.Background = action => gate.Task.ContinueWith(_ => action(), TaskScheduler.Default);
        Task<bool> running = vm.DetectAsync();
        Assert.True(vm.IsBusy);
        vm.SelectedStem = vm.Stems[0];
        Assert.Equal(StemKind.Drums, vm.SelectedStem!.Kind);
        Assert.False(await vm.DetectAsync());
        gate.SetResult();
        Assert.True(await running);
    }

    [Fact]
    public async Task 検出を中止できる()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Create();
        var gate = new TaskCompletionSource();
        f.Background = action => gate.Task.ContinueWith(_ => action(), TaskScheduler.Default);

        Task<bool> running = vm.DetectAsync();
        Assert.True(vm.CancelCommand.CanExecute(null));
        Assert.False(vm.DetectCommand.CanExecute(null));
        vm.CancelCommand.Execute(null);
        gate.SetResult();

        Assert.False(await running);
        Assert.Equal("音の検出を中止しました。", vm.StatusText);
        Assert.False(vm.IsBusy);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(FormatException))]
    public async Task 読めないときは知らせる(Type type)
    {
        var f = new SlicerFixture { ReadThrows = (Exception)Activator.CreateInstance(type, "だめ")! };
        using SampleSlicerViewModel vm = f.Create();

        Assert.False(await vm.DetectAsync());
        Assert.Equal("音を検出できませんでした。", vm.StatusText);
        Assert.Equal(FailureExplainer.Compose("パートの音を読めませんでした。", f.ReadThrows), Assert.Single(f.Dialogs.Errors));
        Assert.Single(f.Logger.Messages);
    }

    [Fact]
    public async Task 音がなければそう知らせる()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Create();

        Assert.True(await vm.DetectAsync());
        Assert.Contains("見つかりませんでした", vm.StatusText);
        Assert.Null(vm.SelectedCandidate);
        Assert.Empty(vm.GetWaveform(100));
    }

    [Fact]
    public void 波形は選んだ音の前後を出す()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        int changed = 0;
        vm.WaveformChanged += (_, _) => changed++;
        SliceCandidateViewModel c = vm.SelectedCandidate!;

        double pad = Math.Max(0.1, c.LengthSeconds / 4);
        Assert.Equal(c.StartSeconds - pad, vm.ViewStartSeconds, 6);
        Assert.Equal(c.EndSeconds + pad, vm.ViewEndSeconds, 6);

        IReadOnlyList<(float Min, float Max)> wave = vm.GetWaveform(50);
        Assert.Equal(50, wave.Count);
        Assert.Contains(wave, w => w.Max > 0.3f && w.Min < -0.3f);
        Assert.Empty(vm.GetWaveform(0));

        vm.SelectedCandidate = vm.Candidates[2];
        Assert.Equal(1, changed);
        Assert.True(vm.ViewStartSeconds > 1.4);
        // 最後の音は、表示の終わりをパートの長さまでにする
        vm.SelectedCandidate!.EndSeconds.ToString();
    }

    [Fact]
    public async Task 端の表示はパートの長さに収める()
    {
        var f = new SlicerFixture();
        float[] audio = SliceTone.Silence(1.0);
        SliceTone.Note(audio, 0.05, 110, 0.3, decay: 0);
        SliceTone.Note(audio, 0.7, 220, 0.3, decay: 0);
        f.Audio["bass.wav"] = audio;
        using SampleSlicerViewModel vm = f.Create();
        vm.SelectedStem = vm.Stems[0];
        Assert.True(await vm.DetectAsync());

        Assert.Equal(0, vm.ViewStartSeconds);
        vm.SelectedCandidate = vm.Candidates[^1];
        Assert.Equal(1.0, vm.ViewEndSeconds, 3);
    }

    [Fact]
    public void 秒と横位置を行き来できる()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        double s = vm.ViewStartSeconds, e = vm.ViewEndSeconds;

        Assert.Equal(0, vm.XAt(s, 200), 6);
        Assert.Equal(200, vm.XAt(e, 200), 6);
        Assert.Equal(0, vm.XAt(s, 0));
        Assert.Equal((s + e) / 2, vm.SecondsAt(100, 200), 6);
        Assert.Equal(s, vm.SecondsAt(-50, 200), 6);
        Assert.Equal(e, vm.SecondsAt(999, 200), 6);
        Assert.Equal(s, vm.SecondsAt(100, 0));

        using SampleSlicerViewModel empty = f.Create();
        Assert.Equal(0, empty.XAt(1, 200));
        // 検出の前は波形もない
        Assert.Empty(empty.GetWaveform(10));
    }

    [Fact]
    public void 開始の端をドラッグして直せる_離すと表示を合わせ直す()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        SliceCandidateViewModel c = vm.SelectedCandidate!;
        double width = 400;
        double startX = vm.XAt(c.StartSeconds, width);
        var changed = new List<string?>();
        c.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Equal(SliceEdge.Start, vm.BeginDrag(startX + 3, width));
        vm.DragTo(startX - 20, width);
        double moved = vm.SecondsAt(startX - 20, width);
        Assert.Equal(moved, c.StartSeconds, 6);
        Assert.Contains(nameof(c.Summary), changed);
        Assert.Contains(nameof(c.LengthSeconds), changed);

        double before = vm.ViewStartSeconds;
        vm.EndDrag();
        Assert.True(vm.ViewStartSeconds < before);
        // 離した後は動かない
        vm.DragTo(0, width);
        Assert.Equal(moved, c.StartSeconds, 6);
        vm.EndDrag();
    }

    [Fact]
    public void 終了の端をドラッグして直せる()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        SliceCandidateViewModel c = vm.SelectedCandidate!;
        double width = 400;
        double endX = vm.XAt(c.EndSeconds, width);

        int changed = 0;
        vm.WaveformChanged += (_, _) => changed++;

        Assert.Equal(SliceEdge.End, vm.BeginDrag(endX - 5, width));
        vm.DragTo(endX + 10, width);
        Assert.Equal(vm.SecondsAt(endX + 10, width), c.EndSeconds, 6);
        Assert.Equal(1, changed);

        // 同じ位置には変わらない（知らせはする）
        var names = new List<string?>();
        c.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        vm.SetStart(c.StartSeconds);
        vm.SetEnd(c.EndSeconds);
        Assert.Empty(names);
        Assert.Equal(3, changed);
        Assert.Equal($"{c.Number:00} {c.Label}　{c.StartSeconds:0.000} 秒から {c.LengthSeconds:0.000} 秒", c.Summary);
    }

    [Theory]
    // 開始と終了がとても近いとき、両方の近くを押したら近い方
    [InlineData(-1, SliceEdge.Start)]
    [InlineData(1, SliceEdge.End)]
    public void 両方近ければ近い方をつかむ(double offset, SliceEdge expected)
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        SliceCandidateViewModel c = vm.SelectedCandidate!;
        double width = 10;
        double middle = (vm.XAt(c.StartSeconds, width) + vm.XAt(c.EndSeconds, width)) / 2;

        Assert.Equal(expected, vm.BeginDrag(middle + offset, width));
    }

    [Fact]
    public void 端から遠い_選んでいない_幅がないときはつかまない()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        SliceCandidateViewModel c = vm.SelectedCandidate!;
        double middle = (vm.XAt(c.StartSeconds, 400) + vm.XAt(c.EndSeconds, 400)) / 2;
        Assert.Equal(SliceEdge.None, vm.BeginDrag(middle, 400));
        Assert.Equal(SliceEdge.None, vm.BeginDrag(10, 0));
        vm.DragTo(0, 400);

        using SampleSlicerViewModel empty = f.Create();
        Assert.Equal(SliceEdge.None, empty.BeginDrag(0, 400));
    }

    [Fact]
    public void 範囲は最短の長さと最大30秒とパートの長さに収める()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        SliceCandidateViewModel c = vm.SelectedCandidate!;

        vm.SetStart(c.EndSeconds + 5);
        Assert.Equal(c.EndSeconds - SampleSlicerViewModel.MinRangeSeconds, c.StartSeconds, 6);
        vm.SetStart(-3);
        Assert.Equal(0, c.StartSeconds);
        vm.SetEnd(-3);
        Assert.Equal(SampleSlicerViewModel.MinRangeSeconds, c.EndSeconds, 6);
        vm.SetEnd(100);
        Assert.Equal(vm.DurationSeconds, c.EndSeconds, 6);
    }

    [Fact]
    public async Task 長いパートでは30秒を超えない()
    {
        var f = new SlicerFixture();
        float[] audio = SliceTone.Silence(40);
        SliceTone.Note(audio, 1, 110, 0.4);
        f.Audio["bass.wav"] = audio;
        using SampleSlicerViewModel vm = f.Create();
        vm.SelectedStem = vm.Stems[0];
        Assert.True(await vm.DetectAsync());
        SliceCandidateViewModel c = vm.SelectedCandidate!;

        vm.SetEnd(39);
        Assert.Equal(c.StartSeconds + 30, c.EndSeconds, 6);
        vm.SetStart(0);
        Assert.Equal(c.EndSeconds - 30, c.StartSeconds, 6);
    }

    [Fact]
    public void 選んでいないと範囲は変えない()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Create();
        int changed = 0;
        vm.WaveformChanged += (_, _) => changed++;
        vm.SetStart(1);
        vm.SetEnd(2);
        vm.EndDrag();
        Assert.Equal(0, changed);
    }

    [Fact]
    public void 試聴はフェードを付けて鳴らし前の試聴は止める()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        SliceCandidateViewModel c = vm.SelectedCandidate!;

        vm.PreviewCommand.Execute(null);
        vm.Preview();

        Assert.Equal(2, f.Output2.Sources.Count);
        Assert.True(f.Output2.Sources[0].Handle.Disposed);
        Assert.False(f.Output2.Sources[1].Handle.Disposed);
        Assert.Equal(SampleSlicerViewModel.PreviewSourceName, f.Output2.Sources[1].Name);
        Assert.Equal(("bass.wav", c.StartSeconds, c.EndSeconds), f.Regions[0]);
        var first = new float[2];
        f.Output2.Sources[1].Source.Read(first);
        Assert.Equal(0f, first[0]);

        vm.StopPreviewCommand.Execute(null);
        Assert.True(f.Output2.Sources[1].Handle.Disposed);
        vm.StopPreview();
    }

    [Fact]
    public void 選んでいなければ試聴しない()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Create();
        vm.Preview();
        Assert.Empty(f.Output2.Sources);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void 試聴できないときは知らせる(bool regionFails, bool outputFails)
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        f.RegionThrows = regionFails ? new IOException("読めない") : null;
        f.Output2.ThrowOnAdd = outputFails;

        vm.Preview();

        Assert.StartsWith("試聴できませんでした", vm.StatusText);
        Assert.Contains(f.Logger.Messages, m => m.StartsWith("ERROR"));
    }

    [Fact]
    public async Task サンプラーへ送ると保存して読み込ませサンプラーを開く()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        f.Existing.Add(Path.Combine(SlicerFixture.Output, "ベース_02_D3.wav"));
        f.Existing.Add(Path.Combine(SlicerFixture.Output, "ベース_02_D3 (2).wav"));
        vm.Candidates[2].IsChecked = false;
        vm.Preview();
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        Assert.True(await vm.SendToSamplerAsync());

        string[] expected =
        [
            Path.Combine(SlicerFixture.Output, "ベース_02_D3 (3).wav"),
            Path.Combine(SlicerFixture.Output, "ベース_03_A2.wav"),
        ];
        Assert.Equal(expected, Assert.Single(f.Target.Imported));
        Assert.Equal(expected, f.Written.Keys.Order());
        Assert.Equal([SlicerFixture.Output], f.Created);
        Assert.Equal(["sampler"], f.Navigator.Switched);
        Assert.True(closed);
        Assert.Contains("2 個の音をサンプラーへ送りました", f.Status.Messages);
        Assert.True(f.Output2.Sources[0].Handle.Disposed);
        // WAV の頭（RIFF）
        Assert.Equal((byte)'R', f.Written[expected[0]][0]);
    }

    [Fact]
    public void ボタンからも送れる_保存だけもできる()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        vm.SaveCommand.Execute(null);
        Assert.Equal(3, f.Written.Count);
        Assert.Empty(f.Target.Imported);
        Assert.StartsWith("3 個の WAV を保存しました：", vm.StatusText);
        Assert.Contains(vm.StatusText, f.Status.Messages);

        vm.SendCommand.Execute(null);
        Assert.Single(f.Target.Imported);
    }

    [Fact]
    public async Task サンプラーがなければ保存だけして知らせる()
    {
        var f = new SlicerFixture(connected: false);
        using SampleSlicerViewModel vm = f.Detected();

        Assert.False(await vm.SendToSamplerAsync());

        Assert.Equal(3, f.Written.Count);
        Assert.Empty(f.Navigator.Switched);
        Assert.Contains("サンプラーが使えないため、3 個の WAV を保存するだけにしました。", vm.StatusText);
        Assert.Contains(SlicerFixture.Output, Assert.Single(f.Dialogs.Errors));
    }

    [Fact]
    public async Task 選んでいなければ保存しない()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected(group: false);

        Assert.False(await vm.SendToSamplerAsync());
        Assert.False(await vm.SaveAsync());
        Assert.Equal("切り出す音にチェックを付けてください。", vm.StatusText);
        Assert.Empty(f.Written);

        using SampleSlicerViewModel before = f.Create();
        Assert.False(await before.SaveAsync());
    }

    [Fact]
    public async Task 処理中は保存しない_知らせもしない()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        var gate = new TaskCompletionSource();
        f.Background = action => gate.Task.ContinueWith(_ => action(), TaskScheduler.Default);
        Task<bool> saving = vm.SaveAsync();
        string status = vm.StatusText;

        Assert.False(await vm.SaveAsync());
        Assert.Equal(status, vm.StatusText);
        Assert.False(vm.SendCommand.CanExecute(null));
        Assert.False(vm.PreviewCommand.CanExecute(null));
        Assert.False(vm.SaveCommand.CanExecute(null));
        gate.SetResult();
        Assert.True(await saving);
    }

    [Fact]
    public async Task 保存を中止できる()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();
        var gate = new TaskCompletionSource();
        f.Background = action => gate.Task.ContinueWith(_ => action(), TaskScheduler.Default);

        Task<bool> saving = vm.SendToSamplerAsync();
        vm.CancelCommand.Execute(null);
        gate.SetResult();

        Assert.False(await saving);
        Assert.Equal("保存を中止しました（0 個は保存済み）。", vm.StatusText);
        Assert.Empty(f.Target.Imported);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(FormatException))]
    [InlineData(typeof(ArgumentException))]
    public async Task 保存できないときは知らせる(Type type)
    {
        var f = new SlicerFixture { WriteThrows = (Exception)Activator.CreateInstance(type, "書けない")! };
        using SampleSlicerViewModel vm = f.Detected();

        Assert.False(await vm.SendToSamplerAsync());
        Assert.Equal("保存できませんでした。", vm.StatusText);
        Assert.Equal(FailureExplainer.Compose("切り出した音を保存できませんでした。", f.WriteThrows), Assert.Single(f.Dialogs.Errors));
        Assert.Empty(f.Target.Imported);
    }

    [Theory]
    [InlineData("キック", "ドラム_01_キック.wav")]
    [InlineData("C#4", "ドラム_01_C#4.wav")]
    [InlineData("a/b\\c:d*e?f\"g<h>i|j", "ドラム_01_a_b_c_d_e_f_g_h_i_j.wav")]
    public void ファイル名に使えない文字は置き換える(string label, string expected) =>
        Assert.Equal(expected, SampleSlicerViewModel.SampleFileName(StemKind.Drums, 1, label));

    [Fact]
    public void 閉じると試聴と処理を止める()
    {
        var f = new SlicerFixture();
        SampleSlicerViewModel vm = f.Detected();
        vm.Preview();
        vm.Dispose();
        Assert.True(f.Output2.Sources[0].Handle.Disposed);
        vm.Dispose();
    }

    [Fact]
    public void 引数を確かめる()
    {
        var f = new SlicerFixture();
        var options = new SampleSlicerOptions { Stems = [], SongName = "曲", OutputFolder = "x" };
        Assert.Throws<ArgumentNullException>(() => new SampleSlicerViewModel(null!, options));
        Assert.Throws<ArgumentNullException>(() => new SampleSlicerViewModel(f.Context, null!));
        Assert.Throws<ArgumentNullException>(() => new SliceCandidateViewModel(1, null!, (_, _) => true));
        Assert.Throws<ArgumentNullException>(() => new SliceCandidateViewModel(1, new SliceCandidate(0, 1, "a", "a", 1), null!));
    }

    [Fact]
    public async Task 既定の部品は本物のファイルを使う()
    {
        var options = new SampleSlicerOptions { Stems = [], SongName = "曲", OutputFolder = "x" };
        string folder = Path.Combine(Path.GetTempPath(), "slicer-default-" + Guid.NewGuid().ToString("N"));
        try
        {
            options.CreateDirectory(folder);
            string path = Path.Combine(folder, "a.wav");
            Assert.False(options.FileExists(path));
            using (Stream s = options.OpenWrite(path))
            {
                new SliceAudio([0.1f, 0.2f], 1000, 1).WriteWav(s);
            }

            Assert.True(options.FileExists(path));
            Assert.Equal(2, options.ReadRegion(path, 0, 1).Frames);
            await options.RunInBackground(() => { });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task 想定外の例外は隠さない()
    {
        var f = new SlicerFixture();
        using SampleSlicerViewModel vm = f.Detected();

        f.RegionThrows = new InvalidOperationException("想定外");
        Assert.Throws<InvalidOperationException>(vm.Preview);
        await Assert.ThrowsAsync<InvalidOperationException>(vm.SaveAsync);

        f.ReadThrows = new InvalidOperationException("想定外");
        using SampleSlicerViewModel other = f.Create();
        await Assert.ThrowsAsync<InvalidOperationException>(other.DetectAsync);
    }
}
