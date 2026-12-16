using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>MasteringPreviewViewModel（マスタリングの試聴・自動の解析）のテスト。解析は偽物で置き換える。</summary>
public sealed class MasteringPreviewViewModelTests : IDisposable
{
    private static readonly AudioAnalysis Loud = new(-20, -3, 0, -10);
    private readonly TempDir _dir = new();
    private readonly SequencerSettings _settings = new();
    private readonly List<string> _rendered = new();
    private readonly List<MasteringOptions> _planned = new();
    private readonly List<MasteringSettings?> _applied = new();
    private readonly List<Exception> _errors = new();
    private MasteringPreviewViewModel? _vm;

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    /// <summary>今の曲（変えると解析し直す）</summary>
    private string Key { get; set; } = "曲1";

    /// <summary>鳴らす処理の差し替え（null なら作業用ファイルを作ってすぐ返す）</summary>
    private Func<string, IProgress<double>, CancellationToken, Task<RenderedMix>>? RenderOverride { get; set; }

    /// <summary>設定を決める処理の差し替え（null ならすぐ返す）</summary>
    private Func<RenderedMix, MasteringOptions, CancellationToken, Task<MasteringSettings>>? PlanOverride { get; set; }

    private bool LogErrors { get; set; } = true;

    private MasteringPreviewViewModel Vm => _vm ??= new MasteringPreviewViewModel(
        _settings,
        () => Key,
        (key, progress, token) =>
        {
            _rendered.Add(key);
            return RenderOverride?.Invoke(key, progress, token) ?? Task.FromResult(NewMix());
        },
        (mix, options, token) =>
        {
            _planned.Add(options);
            return PlanOverride?.Invoke(mix, options, token) ?? Task.FromResult(SettingsFor(options));
        },
        settings => _applied.Add(settings),
        report => new SyncProgress(report),
        LogErrors ? ex => _errors.Add(ex) : null);

    private RenderedMix NewMix()
    {
        string path = _dir.File($"mix_{Guid.NewGuid():N}.wav");
        File.WriteAllText(path, "x");
        return new RenderedMix(path, Loud);
    }

    private static MasteringSettings SettingsFor(MasteringOptions options) =>
        new(new MasteringPlan(1, -2, -14, 2, options.TargetLufs, -1), options.Amount * 10);

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    // ───── 作成 ─────

    [Fact]
    public void 作成_nullは例外()
    {
        MasteringPreviewViewModel.RenderMix render = (_, _, _) => Task.FromResult(NewMix());
        MasteringPreviewViewModel.PlanMix plan = (_, o, _) => Task.FromResult(SettingsFor(o));
        Action<MasteringSettings?> apply = _ => { };
        Assert.Throws<ArgumentNullException>(() => new MasteringPreviewViewModel(null!, () => "", render, plan, apply));
        Assert.Throws<ArgumentNullException>(() => new MasteringPreviewViewModel(_settings, null!, render, plan, apply));
        Assert.Throws<ArgumentNullException>(() => new MasteringPreviewViewModel(_settings, () => "", null!, plan, apply));
        Assert.Throws<ArgumentNullException>(() => new MasteringPreviewViewModel(_settings, () => "", render, null!, apply));
        Assert.Throws<ArgumentNullException>(() => new MasteringPreviewViewModel(_settings, () => "", render, plan, null!));
    }

    [Fact]
    public void 作成_設定を読む_範囲外は既定値()
    {
        _settings.MasteringCharacter = "Punch";
        _settings.MasteringAmount = 70;
        _settings.MasteringTargetLufs = -9;
        Assert.Equal(MasteringCharacter.Punch, Vm.Character.Value);
        Assert.Equal(70, Vm.Amount);
        Assert.Equal("70%", Vm.AmountText);
        Assert.Equal(-9, Vm.Target.Value);
        Assert.Equal(new MasteringOptions(MasteringCharacter.Punch, 0.7, -9), Vm.Options);
        Assert.Equal(4, Vm.Characters.Count);
        Assert.Equal(3, Vm.Targets.Count);
        Assert.Equal("-14 LUFS（配信向け）", Vm.Targets[0].Label);

        var other = new SequencerSettings { MasteringCharacter = "不明", MasteringAmount = 150, MasteringTargetLufs = -13 };
        using var vm = new MasteringPreviewViewModel(other, () => "", (_, _, _) => Task.FromResult(NewMix()), (_, o, _) => Task.FromResult(SettingsFor(o)), _ => { });
        Assert.Equal(MasteringCharacter.Balanced, vm.Character.Value);
        Assert.Equal(100, vm.Amount);
        Assert.Equal(-14, vm.Target.Value);
        Assert.False(vm.IsEnabled);
        Assert.Equal("オフ（再生音はそのまま）", vm.Status);
    }

    [Fact]
    public async Task 作成_設定でオンなら次の再生で解析する_既定の進捗とエラー記録なしでも動く()
    {
        _settings.MasteringPreviewEnabled = true;
        LogErrors = false;
        Assert.True(Vm.IsEnabled);
        Assert.Equal("再生すると曲を解析して試聴します", Vm.Status);
        Assert.Empty(_rendered);

        // 一度も解析していないままオフ（取り消すものがない）→ 外すだけ。オフの間は解析しない
        Vm.IsEnabled = false;
        Assert.Null(Assert.Single(_applied));
        await Vm.RefreshAsync();
        Assert.Empty(_rendered);

        _settings.MasteringPreviewEnabled = true;
        // 既定の進捗（Progress<T>）でも動く。失敗しても記録先がなければ落ちない
        using var vm = new MasteringPreviewViewModel(_settings, () => "k", (_, _, _) => throw new InvalidOperationException("broken"), (_, o, _) => Task.FromResult(SettingsFor(o)), _ => { });
        vm.OnPlaybackStarting();
        await vm.RefreshAsync();
        Assert.Equal("解析できませんでした", vm.Status);
    }

    // ───── オン／オフ ─────

    [Fact]
    public async Task オンにすると解析して反映する_オフで外す_同じ値は何もしない()
    {
        var changed = new List<string?>();
        Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        Assert.True(_settings.MasteringPreviewEnabled);
        Assert.Equal(new[] { "曲1" }, _rendered);
        Assert.NotNull(Vm.Current);
        Assert.Same(Vm.Current, _applied[^1]);
        Assert.False(Vm.IsAnalyzing);
        Assert.Equal("試聴中：低域 +1.0dB、高域 -2.0dB、音量 +5.0dB", Vm.Status);
        Assert.Contains(nameof(Vm.IsEnabled), changed);
        Assert.Contains(nameof(Vm.Status), changed);

        changed.Clear();
        Vm.IsEnabled = true;
        Assert.Empty(changed);

        Vm.IsEnabled = false;
        Assert.False(_settings.MasteringPreviewEnabled);
        Assert.Null(_applied[^1]);
        Assert.Equal("オフ（再生音はそのまま）", Vm.Status);
    }

    [Fact]
    public async Task オンに戻す_前回と同じ設定の結果があればすぐ鳴らす_設定が違えば決め直すまで待つ()
    {
        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        MasteringSettings first = Vm.Current!;
        Vm.IsEnabled = false;

        // 結果あり・設定同じ → すぐ反映（解析の完了前）
        var gate = new TaskCompletionSource<MasteringSettings>();
        PlanOverride = (_, _, _) => gate.Task;
        _applied.Clear();
        Vm.IsEnabled = true;
        Assert.Same(first, Assert.Single(_applied));
        gate.SetResult(first);
        await Vm.WhenIdle;

        // 結果あり・設定違う → 決め直すまで反映しない
        Vm.IsEnabled = false;
        Vm.Amount = 20;
        var gate2 = new TaskCompletionSource<MasteringSettings>();
        PlanOverride = (_, _, _) => gate2.Task;
        _applied.Clear();
        Vm.IsEnabled = true;
        Assert.Empty(_applied);
        gate2.SetResult(SettingsFor(Vm.Options));
        await Vm.WhenIdle;
        Assert.Single(_applied);
    }

    [Fact]
    public void オンに戻す_結果がまだなければすぐには鳴らさない()
    {
        var gate = new TaskCompletionSource<RenderedMix>();
        RenderOverride = (_, _, _) => gate.Task;
        Vm.IsEnabled = true;
        Assert.Null(Vm.Current);
        Assert.Empty(_applied);
        Assert.True(Vm.IsAnalyzing);
        Assert.Equal("曲を解析中… 0%（終わるまでは素通し）", Vm.Status);
        gate.SetResult(NewMix());
    }

    // ───── 再生の開始 ─────

    [Fact]
    public async Task 再生開始_オフなら何もしない_同じ曲なら解析し直さない_変わっていれば解析する()
    {
        Vm.OnPlaybackStarting();
        Assert.Empty(_rendered);

        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        Vm.OnPlaybackStarting();
        Assert.Single(_rendered);

        Key = "曲2";
        Vm.OnPlaybackStarting();
        await Vm.WhenIdle;
        Assert.Equal(new[] { "曲1", "曲2" }, _rendered);
    }

    [Fact]
    public async Task 再生開始_同じ曲を解析中なら始め直さない_前回の結果で鳴らす()
    {
        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        Key = "曲2";
        var gate = new TaskCompletionSource<RenderedMix>();
        RenderOverride = (_, progress, _) =>
        {
            progress.Report(0.4);
            return gate.Task;
        };
        Vm.OnPlaybackStarting();
        Vm.OnPlaybackStarting();
        Assert.Equal(new[] { "曲1", "曲2" }, _rendered);
        Assert.Equal(0.4, Vm.Progress);
        Assert.Equal("曲を解析中… 40%（終わるまでは前回の解析で試聴）", Vm.Status);
        gate.SetResult(NewMix());
        await Vm.WhenIdle;
    }

    // ───── 設定の変更 ─────

    [Fact]
    public async Task 設定を変える_試聴中なら鳴らし直さずに決め直す_オフなら何もしない_nullと同じ値は無視()
    {
        Vm.Amount = 30;
        Assert.Equal(30, _settings.MasteringAmount);
        Assert.Empty(_planned);

        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        Vm.Character = Vm.Characters[2];
        await Vm.WhenIdle;
        Vm.Target = Vm.Targets[2];
        await Vm.WhenIdle;
        Vm.Amount = 150;
        await Vm.WhenIdle;
        Assert.Single(_rendered);
        Assert.Equal(new MasteringOptions(MasteringCharacter.Warm, 1, -9), _planned[^1]);
        Assert.Equal("Warm", _settings.MasteringCharacter);
        Assert.Equal(-9, _settings.MasteringTargetLufs);
        Assert.Equal(100, _settings.MasteringAmount);
        int count = _planned.Count;

        Vm.Character = null!;
        Vm.Target = null!;
        Vm.Amount = 100;
        Vm.Character = Vm.Characters[2];
        Vm.Target = Vm.Targets[2];
        await Vm.WhenIdle;
        Assert.Equal(count, _planned.Count);
    }

    [Fact]
    public async Task 設定の読み直し_変わっていれば決め直す_同じなら何もしない()
    {
        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        int count = _planned.Count;
        Vm.ReloadSettings();
        Assert.Equal(count, _planned.Count);

        // 1 つずつ変える（どれか1つでも変われば決め直す）
        _settings.MasteringCharacter = "Clear";
        Vm.ReloadSettings();
        await Vm.WhenIdle;
        Assert.Equal(MasteringCharacter.Clear, Vm.Character.Value);
        _settings.MasteringAmount = 10;
        Vm.ReloadSettings();
        await Vm.WhenIdle;
        Assert.Equal(10, Vm.Amount);
        _settings.MasteringTargetLufs = -11;
        Vm.ReloadSettings();
        await Vm.WhenIdle;
        Assert.Equal(-11, Vm.Target.Value);
        Assert.Equal(count + 3, _planned.Count);
    }

    // ───── 失敗・取り消し ─────

    [Fact]
    public async Task 解析に失敗_理由を出して記録_反映しない_次に成功すれば消える()
    {
        RenderOverride = (_, _, _) => Task.FromException<RenderedMix>(new IOException("ディスクがいっぱい"));
        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        Assert.Equal("解析できませんでした", Vm.Status);   // 見分けられない失敗は元の文を出さない
        Assert.IsType<IOException>(Assert.Single(_errors.Distinct()));
        Assert.Empty(_applied);

        RenderOverride = null;
        await Vm.RefreshAsync();
        Assert.StartsWith("試聴中", Vm.Status);
    }

    [Fact]
    public async Task 取り消し_古い解析が返した音は捨てる_古い進捗は表示しない()
    {
        Vm.IsEnabled = true;
        await Vm.WhenIdle;

        // 曲2 の解析中に曲3 へ
        IProgress<double>? oldProgress = null;
        var gate = new TaskCompletionSource<RenderedMix>();
        RenderOverride = (_, progress, _) =>
        {
            oldProgress = progress;
            return gate.Task;
        };
        Key = "曲2";
        Task old = Vm.RefreshAsync();
        RenderOverride = null;
        Key = "曲3";
        Task next = Vm.RefreshAsync();

        // 取り消された後に返ってきた音（取り消しを見ずに最後まで鳴らした）は使わずに消す
        oldProgress!.Report(0.9);
        Assert.NotEqual(0.9, Vm.Progress);
        RenderedMix stale = NewMix();
        gate.SetResult(stale);
        await old;
        await next;
        Assert.False(File.Exists(stale.Path));
        Assert.Equal(new[] { "曲1", "曲2", "曲3" }, _rendered);
        Assert.Equal(2, _applied.Count);
    }

    [Fact]
    public async Task 取り消し_決め直しの途中で取り消したら反映しない_解析中にオフにしても例外にしない()
    {
        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        var gate = new TaskCompletionSource<MasteringSettings>();
        PlanOverride = (_, _, _) => gate.Task;
        Vm.Amount = 10;
        Task running = Vm.RefreshAsync();
        Vm.IsEnabled = false;
        gate.SetResult(SettingsFor(Vm.Options));
        await running;
        Assert.Null(_applied[^1]);

        // 取り消しで OperationCanceledException になっても失敗扱いにしない
        PlanOverride = (_, _, token) => Task.FromCanceled<MasteringSettings>(new CancellationToken(true));
        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        Assert.DoesNotContain("できませんでした", Vm.Status);
        Assert.Empty(_errors);
    }

    // ───── 後始末 ─────

    [Fact]
    public async Task 後始末_作業用ファイルを消す_二度目は何もしない_後から解析しない()
    {
        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        string[] files = Directory.GetFiles(_dir.Path);
        Assert.Single(files);
        Vm.Dispose();
        Vm.Dispose();
        for (int i = 0; i < 50 && File.Exists(files[0]); i++)
        {
            await Task.Delay(20);
        }

        Assert.False(File.Exists(files[0]));
        await Vm.RefreshAsync();
        Assert.Single(_rendered);
    }

    [Fact]
    public async Task 後始末_解析前でも例外にしない_解析中なら終わってから消す()
    {
        using (var idle = new MasteringPreviewViewModel(_settings, () => "", (_, _, _) => Task.FromResult(NewMix()), (_, o, _) => Task.FromResult(SettingsFor(o)), _ => { }))
        {
            idle.Dispose();
            await idle.WhenIdle;
        }

        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        string first = Directory.GetFiles(_dir.Path).Single();
        var gate = new TaskCompletionSource<RenderedMix>();
        RenderOverride = (_, _, _) => gate.Task;
        Key = "曲2";
        Vm.OnPlaybackStarting();
        Vm.Dispose();
        await Task.Delay(50);
        Assert.True(File.Exists(first)); // 解析中はまだ消さない
        gate.SetResult(NewMix());
        for (int i = 0; i < 50 && Directory.GetFiles(_dir.Path).Length > 0; i++)
        {
            await Task.Delay(20);
        }

        Assert.Empty(Directory.GetFiles(_dir.Path));
    }

    [Fact]
    public async Task 後始末_作業用ファイルを消せなくても例外にしない()
    {
        // 消す先がフォルダ（UnauthorizedAccessException など）・フォルダごと無い（DirectoryNotFoundException＝IOException）
        string folder = _dir.File("folder");
        Directory.CreateDirectory(folder);
        RenderOverride = (_, _, _) => Task.FromResult(new RenderedMix(folder, Loud));
        Vm.IsEnabled = true;
        await Vm.WhenIdle;
        RenderOverride = (_, _, _) => Task.FromResult(new RenderedMix(Path.Combine(_dir.Path, "無い", "a.wav"), Loud));
        Key = "曲2";
        await Vm.RefreshAsync();
        Key = "曲3";
        RenderOverride = null;
        await Vm.RefreshAsync();
        Assert.Empty(_errors);
        Assert.StartsWith("試聴中", Vm.Status);
    }

    // ───── 文 ─────

    [Fact]
    public void 状態の文_無音なら調整なし()
    {
        var silent = new MasteringSettings(new MasteringPlan(0, 0, 0, 1, double.NegativeInfinity, -1), 0);
        Assert.Equal("試聴中（無音のため調整なし）", MasteringPreviewViewModel.Describe(silent));
        var plain = new MasteringSettings(new MasteringPlan(0, -1.25, -20, 2, -14, -1), -3.04);
        Assert.Equal("試聴中：低域 0.0dB、高域 -1.3dB、音量 -3.0dB", MasteringPreviewViewModel.Describe(plain));
    }
}

/// <summary>シーケンサー画面とマスタリング試聴のつながり（本物の解析を使う）のテスト。</summary>
public sealed class SequencerMasteringPreviewTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly MusicSoftware.Sequencer.ViewModels.SequencerViewModel _vm;

    public SequencerMasteringPreviewTests()
    {
        _vm = new MusicSoftware.Sequencer.ViewModels.SequencerViewModel(_env.CreateContext());
        _vm.Document.History.Execute(new MusicSoftware.Sequencer.Editing.AddNotesCommand(
            _vm.Document.SelectedTrack!, new[] { new MusicSoftware.Sequencer.Model.NoteEvent(0, 960, 69, 100) }));
    }

    public void Dispose() => _vm.Dispose();

    [Fact]
    public void ミキサー画面に出す()
    {
        Assert.Same(_vm.MasteringPreview, _vm.Mixer.MasteringPreview);
        Assert.True(_vm.Mixer.HasMasteringPreview);
        Assert.Null(_vm.Player.Mastering);
    }

    [Fact]
    public async Task オンにすると再生に反映_オフで外す_再生の開始で曲の変化を見る()
    {
        _vm.MasteringPreview.IsEnabled = true;
        await _vm.MasteringPreview.WhenIdle;
        Assert.NotNull(_vm.Player.Mastering);
        Assert.Same(_vm.MasteringPreview.Current!.Plan, _vm.Player.Mastering!.Plan);
        Assert.StartsWith("試聴中", _vm.MasteringPreview.Status);

        // 曲を変えて再生 → 解析し直す（再生中に変えても次の再生まで待つ）
        MasteringSettings before = _vm.MasteringPreview.Current;
        _vm.Document.History.Execute(new MusicSoftware.Sequencer.Editing.AddNotesCommand(
            _vm.Document.SelectedTrack!, new[] { new MusicSoftware.Sequencer.Model.NoteEvent(0, 960, 45, 127) }));
        _vm.TogglePlay();
        await _vm.MasteringPreview.WhenIdle;
        _vm.StopTransport();
        Assert.NotSame(before, _vm.MasteringPreview.Current);

        _vm.MasteringPreview.IsEnabled = false;
        Assert.Null(_vm.Player.Mastering);
    }

    [Fact]
    public async Task 再生中にオンにしても解析する_プラグインの状態は写さない()
    {
        _vm.TogglePlay();
        Assert.True(_vm.Player.IsPlaying);
        _vm.MasteringPreview.IsEnabled = true;
        await _vm.MasteringPreview.WhenIdle;
        Assert.NotNull(_vm.Player.Mastering);
        _vm.StopTransport();
    }

    [Fact]
    public async Task 裏の処理_結果_取り消し_失敗を伝える()
    {
        Assert.Equal(3, await MusicSoftware.Sequencer.ViewModels.SequencerViewModel.RunInBackground(() => 3));
        Task<int> canceled = MusicSoftware.Sequencer.ViewModels.SequencerViewModel.RunInBackground<int>(() => throw new OperationCanceledException());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled);
        Assert.True(canceled.IsCanceled);
        Task<int> failed = MusicSoftware.Sequencer.ViewModels.SequencerViewModel.RunInBackground<int>(() => throw new InvalidOperationException("x"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failed);
    }

    [Fact]
    public async Task 書き出しダイアログで変えた設定を読み直す()
    {
        _vm.ExportDialogHandler = d =>
        {
            d.Character = d.Characters[3];
            return false;
        };
        await _vm.ExportAudioAsync();
        Assert.Equal(MasteringCharacter.Balanced, _vm.MasteringPreview.Character.Value);

        _vm.ExportDialogHandler = d =>
        {
            d.Character = d.Characters[3];
            d.Stems = true;
            return true;
        };
        await _vm.ExportAudioAsync(); // フォルダを選ばない → 書き出さないが設定は残す
        Assert.Equal(MasteringCharacter.Punch, _vm.MasteringPreview.Character.Value);
    }
}
