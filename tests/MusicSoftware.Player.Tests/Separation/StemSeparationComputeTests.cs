using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>
/// パート分離の計算のしかた（装置・スレッド数）、ステータスバーの進み具合、窓を閉じている間の完了の知らせのテスト（Issue #119）。
/// </summary>
public class StemSeparationComputeTests
{
    private static readonly string Out = Path.Combine(SeparationFixture.SaveFolder, "曲");

    private static SeparationFixture Ready(int frames = 300)
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, frames);
        return f;
    }

    private static StemSeparationSettings SavedSettings(SeparationFixture f) =>
        (StemSeparationSettings)f.Settings.Sections[StemSeparationViewModel.SettingsSection];

    // ───────────── 選択肢と保存 ─────────────

    [Fact]
    public void はじめは自動と速さ優先()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();

        Assert.Equal(new[] { AiDevice.Auto, AiDevice.CpuOnly }, vm.DeviceOptions.Select(o => o.Device));
        Assert.Equal(new[] { AiThreadMode.Fast, AiThreadMode.Background }, vm.ThreadModeOptions.Select(o => o.Mode));
        Assert.Equal(AiDevice.Auto, vm.SelectedDevice.Device);
        Assert.Equal(AiThreadMode.Fast, vm.SelectedThreadMode.Mode);
        Assert.Equal(OnnxComputeOptions.Default, vm.ComputeOptions);
        Assert.True(vm.CanChangeCompute);
    }

    [Theory]
    [InlineData(AiDevice.CpuOnly, AiThreadMode.Background, AiDevice.CpuOnly, AiThreadMode.Background)]
    [InlineData((AiDevice)7, (AiThreadMode)7, AiDevice.Auto, AiThreadMode.Fast)]
    public void 前回の計算のしかたを読み込む(AiDevice device, AiThreadMode threads, AiDevice expectedDevice, AiThreadMode expectedThreads)
    {
        var f = new SeparationFixture();
        f.Settings.Sections[StemSeparationViewModel.SettingsSection] = new StemSeparationSettings { Device = device, Threads = threads };
        using var vm = f.CreateViewModel();

        Assert.Equal(expectedDevice, vm.SelectedDevice.Device);
        Assert.Equal(expectedThreads, vm.SelectedThreadMode.Mode);
        Assert.Equal(new OnnxComputeOptions(expectedDevice, expectedThreads), StemSeparationViewModel.LoadComputeOptions(f.Context));
    }

    [Fact]
    public void 設定がなければ採譜も自動と速さ優先で引数の誤りは例外()
    {
        var f = new SeparationFixture();

        Assert.Equal(OnnxComputeOptions.Default, StemSeparationViewModel.LoadComputeOptions(f.Context));
        Assert.Throws<ArgumentNullException>(() => StemSeparationViewModel.LoadComputeOptions(null!));
    }

    [Fact]
    public void 装置を変えると保存し同じ値やnullは無視する()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectedDevice = vm.DeviceOptions[1];
        Assert.Equal(AiDevice.CpuOnly, vm.SelectedDevice.Device);
        Assert.Equal(AiDevice.CpuOnly, SavedSettings(f).Device);
        Assert.Equal(AiThreadMode.Fast, SavedSettings(f).Threads);
        Assert.Equal(new[] { nameof(vm.SelectedDevice) }, changed);

        changed.Clear();
        vm.SelectedDevice = new AiDeviceOption(AiDevice.CpuOnly);   // 同じ値
        vm.SelectedDevice = null!;
        Assert.Empty(changed);
        Assert.Equal(AiDevice.CpuOnly, vm.SelectedDevice.Device);
    }

    [Fact]
    public void スレッド数を変えると保存し同じ値やnullは無視する()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectedThreadMode = vm.ThreadModeOptions[1];
        Assert.Equal(AiThreadMode.Background, vm.SelectedThreadMode.Mode);
        Assert.Equal(AiThreadMode.Background, SavedSettings(f).Threads);
        Assert.Equal(AiDevice.Auto, SavedSettings(f).Device);
        Assert.Equal(new[] { nameof(vm.SelectedThreadMode) }, changed);
        Assert.Equal(new OnnxComputeOptions(AiDevice.Auto, AiThreadMode.Background), vm.ComputeOptions);

        changed.Clear();
        vm.SelectedThreadMode = new AiThreadModeOption(AiThreadMode.Background);   // 同じ値
        vm.SelectedThreadMode = null!;
        Assert.Empty(changed);
    }

    [Fact]
    public async Task 処理中は計算のしかたを変えられない()
    {
        var f = Ready();
        StemSeparationViewModel? vm = null;
        var during = new List<bool>();
        f.ModelFactory = _ => new FakeStemModel
        {
            OnRun = _ =>
            {
                during.Add(vm!.CanChangeCompute);
                vm.SelectedDevice = vm.DeviceOptions[1];
                vm.SelectedThreadMode = vm.ThreadModeOptions[1];
            },
        };
        vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.SeparateAsync();

        Assert.False(during[0]);
        Assert.Equal(AiDevice.Auto, vm.SelectedDevice.Device);
        Assert.Equal(AiThreadMode.Fast, vm.SelectedThreadMode.Mode);
        Assert.True(vm.CanChangeCompute);
        Assert.Contains(nameof(vm.CanChangeCompute), changed);
        vm.Dispose();
    }

    // ───────────── 分離に使う ─────────────

    [Fact]
    public async Task 選んだ計算のしかたでモデルを開く()
    {
        var f = Ready();
        using var vm = f.CreateViewModel();
        vm.SelectedDevice = vm.DeviceOptions[1];
        vm.SelectedThreadMode = vm.ThreadModeOptions[1];
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(new[] { new OnnxComputeOptions(AiDevice.CpuOnly, AiThreadMode.Background) }, f.OpenedModelCompute);
    }

    [Fact]
    public void 同じ計算のしかたならモデルを使い回し変えたら開き直す()
    {
        var f = Ready();
        var models = new List<FakeStemModel>();
        f.ModelFactory = _ =>
        {
            var model = new FakeStemModel();
            models.Add(model);
            return model;
        };
        using var service = new StemSeparationService(f.Deps);

        service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None);                                  // 省略は自動・速さ優先
        service.Separate(SeparationFixture.Song, Out + "2", null, CancellationToken.None, compute: OnnxComputeOptions.Default);
        Assert.Single(models);
        Assert.Equal(new[] { OnnxComputeOptions.Default }, f.OpenedModelCompute);

        service.Separate(SeparationFixture.Song, Out + "3", null, CancellationToken.None, compute: OnnxComputeOptions.CpuOnly);
        Assert.Equal(2, models.Count);
        Assert.True(models[0].Disposed);
        Assert.Equal(OnnxComputeOptions.CpuOnly, f.OpenedModelCompute[1]);

        service.Dispose();
        Assert.True(models[1].Disposed);
    }

    [Fact]
    public void 結果に計算した装置と_CPU_に戻した理由を入れる()
    {
        var f = Ready();
        var reason = new InvalidOperationException("GPU が止まりました");
        f.ModelFactory = _ => new FakeStemModel { Accelerator = OnnxAccelerator.DirectML, FallbackReason = reason };
        using var service = new StemSeparationService(f.Deps);

        StemSeparationResult result = service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None);

        Assert.Equal(OnnxAccelerator.DirectML, result.Accelerator);
        Assert.Same(reason, result.FallbackReason);
    }

    [Fact]
    public void モデルの既定の装置は_CPU()
    {
        IStemModel model = new MinimalStemModel();

        Assert.Equal(OnnxAccelerator.Cpu, model.Accelerator);
        Assert.Null(model.FallbackReason);
    }

    [Fact]
    public async Task GPU_で計算したら完了の表示に出す()
    {
        var f = Ready();
        f.ModelFactory = _ => new FakeStemModel { Accelerator = OnnxAccelerator.DirectML };
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Contains("計算：GPU（DirectML）", vm.StatusText);
        Assert.DoesNotContain(f.Logger.Messages, m => m.StartsWith("WARN", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GPU_から_CPU_に戻したら記録に残す()
    {
        var f = Ready();
        f.ModelFactory = _ => new FakeStemModel { FallbackReason = new InvalidOperationException("ドライバーが古い") };
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Contains("計算：CPU", vm.StatusText);
        Assert.Contains(f.Logger.Messages, m => m.StartsWith("WARN パート分離の GPU を使えなかったため", StringComparison.Ordinal) && m.Contains("ドライバーが古い", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GPU_で失敗したら理由を出し次からは_CPU_だけにする()
    {
        var f = Ready();
        var models = new Queue<FakeStemModel>([
            new FakeStemModel { FallbackReason = new InvalidOperationException("Non-zero status code ... DmlFusedNode_0_0 ... 8007000e") },
            new FakeStemModel(),
        ]);
        f.ModelFactory = _ => models.Dequeue();
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.SeparateAsync();

        Assert.Contains("計算：CPU）。GPU のメモリが足りない、または一度に扱える大きさを超えたため、CPU で計算しました。次からは「CPU だけ」で計算します（「計算」で自動に戻せます）。", vm.StatusText);
        Assert.Equal(AiDevice.CpuOnly, vm.SelectedDevice.Device);
        Assert.Equal(AiDevice.CpuOnly, SavedSettings(f).Device);
        Assert.Contains(nameof(vm.SelectedDevice), changed);

        // 次の分離は CPU だけで開き、説明は付かない
        await vm.SeparateAsync();
        Assert.Equal(new[] { OnnxComputeOptions.Default, OnnxComputeOptions.CpuOnly }, f.OpenedModelCompute);
        Assert.DoesNotContain("次からは", vm.StatusText);

        // 「計算」で自動に戻せる
        vm.SelectedDevice = vm.DeviceOptions[0];
        Assert.Equal(AiDevice.Auto, SavedSettings(f).Device);
    }

    /// <summary>判定条件網羅：エラー番号 8007000E を含むか（大文字・小文字は区別しない）。</summary>
    [Theory]
    [InlineData("... Exception(2) 8007000E ...", "GPU のメモリが足りない、または一度に扱える大きさを超えたため")]
    [InlineData("... 8007000e ...", "GPU のメモリが足りない、または一度に扱える大きさを超えたため")]
    [InlineData("DirectML の登録に失敗", "GPU の準備や計算に失敗したため")]
    public void 戻した理由の説明(string message, string expected) =>
        Assert.Equal(expected, OnnxCompute.DescribeFallback(new InvalidOperationException(message)));

    [Fact]
    public void 戻した理由が_null_なら例外() =>
        Assert.Throws<ArgumentNullException>(() => OnnxCompute.DescribeFallback(null!));

    [Fact]
    public async Task モデルの取得後の確認は_CPU_で開く()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(new byte[StemModelInfo.MinBytes])) };
        using var vm = f.CreateViewModel();

        Assert.True(await vm.DownloadModelAsync());

        Assert.Equal(new[] { OnnxComputeOptions.CpuOnly }, f.OpenedModelCompute);
    }

    // ───────────── ステータスバー・窓を閉じている間の完了 ─────────────

    [Fact]
    public async Task 進み具合をステータスバーの共通の場所に出す_お知らせの履歴には残さない()
    {
        var f = Ready(frames: 44100 * 2);
        f.ModelFactory = _ => new FakeStemModel(segmentLength: 44100) { OnRun = _ => f.Time.Advance(TimeSpan.FromSeconds(10)) };
        using var vm = f.CreateViewModel(windowOpen: false);
        f.Dialogs.ConfirmResult = false;
        vm.SetSource(SeparationFixture.Song);
        var seen = new List<string>();
        var completed = new List<string>();
        f.Tasks.Changed += (_, _) => seen.Add(f.Tasks.Summary.Text);
        f.Tasks.Completed += (_, t) => completed.Add(t.Name);
        var windowTexts = new List<string>();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.StatusText)) windowTexts.Add(vm.StatusText); };

        await vm.SeparateAsync();

        // 進み具合はステータスバーの共通の場所（Issue #181）。お知らせには終わったときの1件だけ
        Assert.Contains("パート分離…", seen);
        Assert.Contains(seen, t => t.StartsWith("パート分離 ", StringComparison.Ordinal) && t.EndsWith('%'));
        Assert.Equal(new[] { "パート分離" }, completed);
        Assert.Empty(f.Tasks.Running);
        Assert.DoesNotContain(f.Status.Messages, m => m.StartsWith("パート分離：", StringComparison.Ordinal));
        Assert.Contains(f.Status.Messages, m => m.StartsWith("パート分離が終わりました（", StringComparison.Ordinal));
        Assert.Contains(windowTexts, t => t.Contains("残り", StringComparison.Ordinal));   // 窓の中の文は今までどおり残り時間つき
    }

    /// <summary>複数条件網羅：窓が閉じているか × 「開く」を選んだか（窓が開いていれば尋ねない）。</summary>
    [Theory]
    [InlineData(true, true, 0, 0)]
    [InlineData(true, false, 0, 0)]
    [InlineData(false, true, 1, 1)]
    [InlineData(false, false, 1, 0)]
    public async Task 窓を閉じている間に終わったら知らせて開くか尋ねる(bool windowOpen, bool answer, int confirms, int requests)
    {
        var f = Ready();
        using var vm = f.CreateViewModel(windowOpen: windowOpen);
        f.Dialogs.ConfirmResult = answer;
        int requested = 0;
        vm.ShowWindowRequested += (sender, _) =>
        {
            Assert.Same(vm, sender);
            requested++;
        };
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(confirms, f.Dialogs.ConfirmCount);
        Assert.Equal(requests, requested);
        Assert.True(vm.HasStems);   // 尋ねる前にパートは読み込んである
        if (confirms > 0)
        {
            Assert.Contains("「曲」のパート分離が終わりました", f.Dialogs.ConfirmMessages[0]);
        }
    }

    [Fact]
    public async Task 開くを選んでも受け手がいなければ何もしない()
    {
        var f = Ready();
        using var vm = f.CreateViewModel(windowOpen: false);
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(1, f.Dialogs.ConfirmCount);
        Assert.True(vm.HasStems);
    }

    [Fact]
    public async Task 中止や失敗のときは完了の確認を出さない()
    {
        var f = Ready();
        f.ModelFactory = _ => new FakeStemModel { ThrowOnRun = new IOException("読めません") };
        using var vm = f.CreateViewModel(windowOpen: false);
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(0, f.Dialogs.ConfirmCount);
        Assert.Single(f.Dialogs.Errors);
    }

    [Fact]
    public void 窓が開いているかを知らせる()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel(windowOpen: false);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.IsWindowOpen = true;
        vm.IsWindowOpen = true;   // 同じ値は知らせない

        Assert.True(vm.IsWindowOpen);
        Assert.Equal(new[] { nameof(vm.IsWindowOpen) }, changed);
    }

    /// <summary>既定の Accelerator・FallbackReason を確かめるための最小のモデル</summary>
    private sealed class MinimalStemModel : IStemModel
    {
        public int SegmentLength => 1;
        public int StemCount => 1;
        public void Run(ReadOnlySpan<float> mix, Span<float> stems) { }
        public void Dispose() { }
    }
}
