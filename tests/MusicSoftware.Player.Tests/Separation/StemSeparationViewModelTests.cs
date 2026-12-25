using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>「パート分離」画面の ViewModel のテスト。</summary>
public class StemSeparationViewModelTests
{
    private static readonly string Out = Path.Combine(SeparationFixture.SaveFolder, "曲");

    private static SeparationFixture Ready(int frames = 300)
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, frames);
        return f;
    }

    private static string StemPath(string folder, StemKind kind) => Path.Combine(folder, StemKinds.FileName(kind));

    // ───────────── はじめの状態・曲の選択 ─────────────

    [Fact]
    public void はじめは曲が未選択で保存先は既定()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();

        Assert.Null(vm.SourcePath);
        Assert.Equal("（曲を選んでください）", vm.SourceName);
        Assert.Equal(SeparationFixture.SaveFolder, vm.SaveFolder);
        Assert.False(vm.CanSeparate);
        Assert.False(vm.SeparateCommand.CanExecute(null));
        Assert.False(vm.IsModelInstalled);
        Assert.Contains("未取得", vm.ModelStatusText);
        Assert.True(vm.DownloadModelCommand.CanExecute(null));
        Assert.False(vm.HasStems);
        Assert.False(vm.PlayPauseCommand.CanExecute(null));
        Assert.False(vm.ExportMixCommand.CanExecute(null));
        Assert.Equal("00:00 / 00:00", vm.PositionText.Replace("0:00", "00:00", StringComparison.Ordinal).Replace("000:00", "00:00", StringComparison.Ordinal));
    }

    [Fact]
    public void 前回の保存先を読み込み保存先の変更を保存する()
    {
        var f = new SeparationFixture();
        f.Settings.Sections[StemSeparationViewModel.SettingsSection] = new StemSeparationSettings { SaveFolder = "前回" };
        using var vm = f.CreateViewModel();
        Assert.Equal("前回", vm.SaveFolder);

        f.Dialogs.FolderResult = null;
        vm.ChangeFolderCommand.Execute(null);
        Assert.Equal("前回", vm.SaveFolder);   // キャンセル

        f.Dialogs.FolderResult = "新しい";
        vm.ChangeFolderCommand.Execute(null);
        Assert.Equal("新しい", vm.SaveFolder);
        Assert.Equal("新しい", ((StemSeparationSettings)f.Settings.Sections[StemSeparationViewModel.SettingsSection]).SaveFolder);
    }

    [Fact]
    public void 曲を選ぶと分離できるようになる()
    {
        var f = Ready();
        using var vm = f.CreateViewModel();

        f.Dialogs.OpenResults.Enqueue([]);           // キャンセル
        vm.ChooseFileCommand.Execute(null);
        Assert.Null(vm.SourcePath);

        f.Dialogs.OpenResults.Enqueue([SeparationFixture.Song]);
        vm.ChooseFileCommand.Execute(null);
        Assert.Equal(SeparationFixture.Song, vm.SourcePath);
        Assert.Equal("曲.mp3", vm.SourceName);
        Assert.True(vm.CanSeparate);
        Assert.Contains(SupportedFormats.AudioFilter, f.Dialogs.OpenFilters);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void 空の曲は無視する(string? path)
    {
        using var vm = Ready().CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        vm.SetSource(path);

        Assert.Equal(SeparationFixture.Song, vm.SourcePath);
    }

    [Fact]
    public void 引数の誤り()
    {
        var f = new SeparationFixture();
        Assert.Throws<ArgumentNullException>(() => new StemSeparationViewModel(null!, f.Deps, _ => { }, () => { }));
        Assert.Throws<ArgumentNullException>(() => new StemSeparationViewModel(f.Context, null!, _ => { }, () => { }));
        Assert.Throws<ArgumentNullException>(() => new StemSeparationViewModel(f.Context, f.Deps, null!, () => { }));
        Assert.Throws<ArgumentNullException>(() => new StemSeparationViewModel(f.Context, f.Deps, _ => { }, null!));
    }

    // ───────────── 分離 ─────────────

    [Fact]
    public async Task 分離するとパートを読み込み状態を知らせる()
    {
        var f = Ready();
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);
        var busy = new List<bool>();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.IsBusy)) busy.Add(vm.IsBusy); };

        await vm.SeparateAsync();

        Assert.Equal(new[] { true, false }, busy);
        Assert.StartsWith("分離しました", vm.StatusText);
        Assert.Contains(f.Status.Messages, m => m.StartsWith("パート分離が終わりました（", StringComparison.Ordinal));
        Assert.Contains("計算：CPU", vm.StatusText);
        Assert.Equal(0, f.Dialogs.ConfirmCount);   // 窓が開いていれば完了の確認は出さない
        Assert.Equal(Out, vm.ResultFolder);
        Assert.True(vm.HasStems);
        Assert.Equal(new[] { "ドラム", "ベース", "その他", "ボーカル" }, vm.Stems.Select(s => s.Name));
        Assert.Equal(StemPath(Out, StemKind.Vocals), vm.Stems[3].Path);
        Assert.Single(f.Output.Sources);
        Assert.Equal(300.0 / 44100, vm.DurationSeconds, 4);
        Assert.True(vm.PlayPauseCommand.CanExecute(null));
        Assert.True(vm.ExportMixCommand.CanExecute(null));
        Assert.Equal(100, vm.ProgressPercent, 1);
        Assert.False(vm.IsIndeterminate);
    }

    [Fact]
    public async Task 進み具合と残り時間を表示する()
    {
        var f = Ready(frames: 44100 * 2);
        // 区間を処理するたびに時計を進める
        f.ModelFactory = _ => new FakeStemModel(segmentLength: 44100) { OnRun = _ => f.Time.Advance(TimeSpan.FromSeconds(10)) };
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);
        var texts = new List<string>();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.StatusText)) texts.Add(vm.StatusText); };

        await vm.SeparateAsync();

        Assert.Contains(texts, t => t.StartsWith("分離しています…", StringComparison.Ordinal) && t.Contains("残り", StringComparison.Ordinal));
        Assert.Contains("かかりました", vm.StatusText);
    }

    [Fact]
    public void 処理中でなければ進み具合の知らせは無視する()
    {
        var f = Ready();
        f.Dispatcher.Immediate = false;   // 知らせを後で処理する
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        Task task = vm.SeparateAsync();
        Assert.True(task.IsCompleted);
        f.Dispatcher.RunPending();         // 終わったあとに届いた進み具合

        Assert.StartsWith("分離しました", vm.StatusText);
    }

    [Fact]
    public async Task 曲がなければ分離しない()
    {
        var f = Ready();
        using var vm = f.CreateViewModel();

        await vm.SeparateAsync();

        Assert.Empty(f.OpenedModels);
        Assert.Equal(string.Empty, vm.StatusText);
    }

    [Fact]
    public async Task 同じ曲を二度分離すると番号付きのフォルダになり前のパートは閉じる()
    {
        var f = Ready();
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();
        await vm.SeparateAsync();

        Assert.Equal(Out + " (2)", vm.ResultFolder);
        Assert.True(f.Output.Sources[0].Handle.Disposed);
    }

    [Fact]
    public async Task モデルが無ければ確認してから取得して分離する()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(new byte[StemModelInfo.MinBytes])) };
        f.AddSong(SeparationFixture.Song, 100);
        using var vm = f.CreateViewModel();
        var log = new TaskLog(f.Tasks);
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(1, f.Dialogs.ConfirmCount);
        Assert.True(vm.IsModelInstalled);
        Assert.Contains("取得済み", vm.ModelStatusText);
        Assert.False(vm.DownloadModelCommand.CanExecute(null));
        Assert.True(vm.HasStems);
        Assert.Equal(new[] { "AI モデルの取得", "パート分離" }, log.Completed);   // ステータスバー・タスクバーに出して、終わりを知らせる（Issue #181）
        Assert.Empty(f.Tasks.Running);
    }

    [Fact]
    public async Task モデルの取得を断ったら分離しない()
    {
        var f = new SeparationFixture();
        f.AddSong(SeparationFixture.Song, 100);
        f.Dialogs.ConfirmResult = false;
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.False(vm.HasStems);
        Assert.False(vm.IsBusy);
        Assert.Empty(f.OpenedModels);
    }

    [Fact]
    public async Task モデルが壊れていたら消して取得し直せるようにする()
    {
        var f = Ready();
        f.ModelFactory = _ => throw new InvalidDataException("壊れています");
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Contains(f.ModelPath, f.Deleted);
        Assert.False(vm.IsModelInstalled);
        Assert.Equal("AI モデルを開けませんでした。", vm.StatusText);
        Assert.Contains("取得し直します", f.Dialogs.Errors.Single());
        Assert.Contains(f.Logger.Messages, m => m.StartsWith("ERROR", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 分離に失敗したら知らせる()
    {
        var f = Ready();
        f.OpenDecoderThrows = new FileNotFoundException("Could not find the song");
        using var vm = f.CreateViewModel();
        var log = new TaskLog(f.Tasks);
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal("分離できませんでした。", vm.StatusText);
        Assert.Contains("原因：ファイルまたはフォルダが見つかりません。", f.Dialogs.Errors.Single());
        Assert.DoesNotContain("Could not find the song", f.Dialogs.Errors.Single());   // 元の文はログと詳しい内容だけ
        Assert.False(vm.IsBusy);
        Assert.True(log.Showed("パート分離…"));
        Assert.Empty(log.Completed);   // 失敗では終わりを知らせない
        Assert.Empty(f.Tasks.Running);
    }

    [Fact]
    public async Task 中止すると中止したと表示する()
    {
        var f = Ready(frames: 1000);
        StemSeparationViewModel? vm = null;
        f.ModelFactory = _ => new FakeStemModel { OnRun = _ => vm!.CancelCommand.Execute(null) };
        vm = f.CreateViewModel();
        var log = new TaskLog(f.Tasks);
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal("分離を中止しました。", vm.StatusText);
        Assert.Empty(f.Dialogs.Errors);
        Assert.False(vm.HasStems);
        vm.Dispose();
        Assert.Empty(log.Completed);   // 中止では終わりを知らせない
        Assert.Empty(f.Tasks.Running);
    }

    [Fact]
    public async Task 処理中は曲を変えられず中止だけできる()
    {
        var f = Ready();
        StemSeparationViewModel? vm = null;
        var during = new List<bool>();
        f.ModelFactory = _ => new FakeStemModel
        {
            OnRun = _ =>
            {
                during.Add(vm!.IsBusy);
                during.Add(vm.CancelCommand.CanExecute(null));
                during.Add(vm.ChooseFileCommand.CanExecute(null));
                during.Add(vm.SeparateCommand.CanExecute(null));
                vm.SetSource("別の曲.mp3");
            },
        };
        vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(new[] { true, true, false, false }, during.Take(4));
        Assert.Equal(SeparationFixture.Song, vm.SourcePath);
        vm.Dispose();
    }

    // ───────────── モデルの取得 ─────────────

    [Fact]
    public async Task モデルの取得の進み具合を表示する()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(new byte[StemModelInfo.MinBytes])) };
        using var vm = f.CreateViewModel();
        var log = new TaskLog(f.Tasks);
        var texts = new List<string>();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.StatusText)) texts.Add(vm.StatusText); };

        Assert.True(await vm.DownloadModelAsync());

        Assert.Contains(texts, t => t.EndsWith("/ 10 MB", StringComparison.Ordinal));
        Assert.Equal("AI モデルを取得しました。", vm.StatusText);
        Assert.Contains(log.Texts, t => t.StartsWith("AI モデルの取得 ", StringComparison.Ordinal) && t.EndsWith('%'));
        Assert.Equal(new[] { "AI モデルの取得" }, log.Completed);
    }

    [Fact]
    public async Task 大きさが分からないときは受け取った量だけ表示する()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(new byte[StemModelInfo.MinBytes], withLength: false)) };
        using var vm = f.CreateViewModel();
        var log = new TaskLog(f.Tasks);
        var texts = new List<string>();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.StatusText)) texts.Add(vm.StatusText); };

        Assert.True(await vm.DownloadModelAsync());

        Assert.Contains(texts, t => t == "AI モデルを取得しています… 10 MB");
        Assert.True(vm.IsIndeterminate is false);
        Assert.DoesNotContain(log.Texts, t => t.EndsWith('%'));   // 大きさが分からなければ進み具合は「…」のまま
        Assert.Equal(new[] { "AI モデルの取得" }, log.Completed);
    }

    [Fact]
    public async Task モデルの取得に失敗したら知らせる()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)) };
        using var vm = f.CreateViewModel();
        var log = new TaskLog(f.Tasks);

        Assert.False(await vm.DownloadModelAsync());

        Assert.Equal("モデルを取得できませんでした。", vm.StatusText);
        Assert.Contains("インターネット", f.Dialogs.Errors.Single());
        Assert.Empty(log.Completed);
        Assert.Empty(f.Tasks.Running);
    }

    [Fact]
    public async Task モデルの取得を中止できる()
    {
        StemSeparationViewModel? vm = null;
        var f = new SeparationFixture
        {
            Http = new FakeHttpHandler((_, ct) =>
            {
                vm!.CancelCommand.Execute(null);
                ct.ThrowIfCancellationRequested();
                return FakeHttpHandler.Ok([]);
            }),
        };
        vm = f.CreateViewModel();
        var log = new TaskLog(f.Tasks);

        Assert.False(await vm.DownloadModelAsync());

        Assert.Equal("モデルの取得を中止しました。", vm.StatusText);
        Assert.Empty(f.Dialogs.Errors);
        vm.Dispose();
        Assert.Empty(log.Completed);
        Assert.Empty(f.Tasks.Running);
    }

    [Fact]
    public async Task 処理中はモデルを取得しない()
    {
        var f = Ready();
        StemSeparationViewModel? vm = null;
        bool? result = null;
        f.ModelFactory = _ => new FakeStemModel { OnRun = _ => result ??= vm!.DownloadModelAsync().Result };
        vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.False(result);
        Assert.Equal(0, f.Dialogs.ConfirmCount);
        vm.Dispose();
    }

    // ───────────── パートの再生 ─────────────

    private static async Task<(SeparationFixture F, StemSeparationViewModel Vm)> Separated(Action? pause = null, List<IReadOnlyList<string>>? added = null)
    {
        var f = Ready(frames: 44100);
        StemSeparationViewModel vm = f.CreateViewModel(added, pause);
        vm.SetSource(SeparationFixture.Song);
        await vm.SeparateAsync();
        return (f, vm);
    }

    [Fact]
    public async Task 再生するとプレイヤーを止めて一時停止もできる()
    {
        int paused = 0;
        var (f, vm) = await Separated(() => paused++);
        using var _ = vm;

        vm.PlayPauseCommand.Execute(null);
        Assert.True(vm.IsPlaying);
        Assert.Equal(1, paused);

        vm.PlayPauseCommand.Execute(null);
        Assert.False(vm.IsPlaying);
        Assert.Equal(1, paused);
    }

    [Fact]
    public async Task 出力先のスピーカーがなければメッセージを出して再生しない()
    {
        int paused = 0;
        var (f, vm) = await Separated(() => paused++);
        using var _ = vm;
        f.Output.IsDeviceOpen = false;

        vm.PlayPauseCommand.Execute(null);

        Assert.False(vm.IsPlaying);
        Assert.Equal(0, paused);   // プレイヤーも止めない
        Assert.Single(f.Dialogs.Errors);
    }

    [Fact]
    public async Task 位置を動かし停止で先頭へ戻る()
    {
        var (f, vm) = await Separated();
        using var _ = vm;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.PositionSeconds = 0.5;
        Assert.Equal(0.5, vm.PositionSeconds, 2);
        vm.PositionSeconds = -3;
        Assert.Equal(0, vm.PositionSeconds);

        vm.PlayPauseCommand.Execute(null);
        vm.StopCommand.Execute(null);
        Assert.False(vm.IsPlaying);
        Assert.Equal(0, vm.PositionSeconds);
        Assert.Contains(nameof(vm.PositionText), changed);
    }

    [Fact]
    public async Task 定期処理はパートがあるときだけ位置を知らせる()
    {
        var f = new SeparationFixture();
        using var empty = f.CreateViewModel();
        var changed = new List<string?>();
        empty.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        empty.Tick();
        Assert.Empty(changed);

        var (_, vm) = await Separated();
        using var __ = vm;
        changed.Clear();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.Tick();
        Assert.Contains(nameof(vm.PositionSeconds), changed);
    }

    [Fact]
    public async Task ミュートとソロを再生に反映する()
    {
        var (f, vm) = await Separated();
        using var _ = vm;
        var source = f.Output.Sources.Single().Source;

        vm.Stems[3].IsSolo = true;        // ボーカルだけ
        vm.Stems[3].Volume = 0.5;
        vm.PlayPauseCommand.Execute(null);
        var buffer = new float[20];
        vm.PositionSeconds = 0;
        source.Read(buffer);

        // 入力（左 = (i%1000)/1000）× 4（ボーカルの係数）× 0.5
        float[] song = SeparationFixture.MakeStereo(10);
        Assert.Equal(song[8] * 4 * 0.5f, buffer[8], 4);

        vm.Stems[3].IsMuted = true;       // ソロのパートをミュート → 何も鳴らない
        source.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(0f, v));
    }

    [Fact]
    public async Task 最後まで再生したら再生中の表示を消す()
    {
        var (f, vm) = await Separated();
        using var _ = vm;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.PlayPauseCommand.Execute(null);
        vm.PositionSeconds = 1.0;          // 終わり
        f.Output.Sources.Single().Source.Read(new float[16]);

        Assert.False(vm.IsPlaying);
        Assert.Contains(nameof(vm.IsPlaying), changed);
    }

    // ───────────── 書き出し ─────────────

    [Fact]
    public async Task 今の聞こえ方で書き出してプレイリストに追加する()
    {
        var added = new List<IReadOnlyList<string>>();
        var (f, vm) = await Separated(added: added);
        using var _ = vm;
        var log = new TaskLog(f.Tasks);
        vm.Stems[3].IsMuted = true;       // ボーカルなし（カラオケ）
        string output = Path.Combine(SeparationFixture.Root, "伴奏.wav");
        f.Dialogs.SaveResult = output;

        await vm.ExportMixAsync();

        Assert.True(f.Files.ContainsKey(output));
        Assert.Equal(output, added.Single().Single());
        Assert.Contains("伴奏.wav", vm.StatusText);
        float[] mixed = SeparationFixture.ReadWav(f.Files[output]);
        float[] song = SeparationFixture.MakeStereo(10);
        Assert.Equal(song[8] * (1 + 2 + 3), mixed[8], 4);   // ドラム+ベース+その他
        Assert.Equal(new[] { "パートの書き出し" }, log.Completed);   // ステータスバー・タスクバーに出して終わりを知らせる（Issue #181）
    }

    [Fact]
    public async Task 書き出す名前は鳴っているパートで決まる()
    {
        var (f, vm) = await Separated();
        using var _ = vm;

        Assert.Equal("曲_全パート.wav", vm.MixFileName(anySolo: false));

        vm.Stems[3].IsMuted = true;
        Assert.Equal("曲_ドラム+ベース+その他.wav", vm.MixFileName(anySolo: false));

        vm.Stems[3].IsMuted = false;
        vm.Stems[1].IsSolo = true;
        Assert.Equal("曲_ベース.wav", vm.MixFileName(anySolo: true));
    }

    [Fact]
    public void 結果がなければ書き出す名前は曲()
    {
        using var vm = new SeparationFixture().CreateViewModel();
        Assert.Equal("曲_全パート.wav", vm.MixFileName(anySolo: false));
    }

    [Fact]
    public async Task 書き出し先を選ばなければ何もしない()
    {
        var (f, vm) = await Separated();
        using var _ = vm;
        f.Dialogs.SaveResult = null;
        string before = vm.StatusText;

        await vm.ExportMixAsync();

        Assert.Equal(before, vm.StatusText);
    }

    [Fact]
    public async Task 鳴っているパートがなければ書き出さない()
    {
        var (f, vm) = await Separated();
        using var _ = vm;
        foreach (var stem in vm.Stems)
        {
            stem.Volume = 0;
        }

        await vm.ExportMixAsync();

        Assert.Contains("鳴っているパートがありません", f.Dialogs.Errors.Single());
    }

    [Fact]
    public async Task パートがなければ書き出さない()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();
        f.Dialogs.SaveResult = "x.wav";

        await vm.ExportMixAsync();

        Assert.False(f.Files.ContainsKey("x.wav"));
    }

    [Fact]
    public async Task 書き出しに失敗したら知らせる()
    {
        var (f, vm) = await Separated();
        using var _ = vm;
        var log = new TaskLog(f.Tasks);
        f.Dialogs.SaveResult = Path.Combine(SeparationFixture.Root, "x.wav");
        f.OpenWriteThrows = p => p.EndsWith("x.wav", StringComparison.Ordinal);

        await vm.ExportMixAsync();

        Assert.Equal("書き出せませんでした。", vm.StatusText);
        Assert.StartsWith("書き出せませんでした。\n\n原因：", f.Dialogs.Errors.Single());
        Assert.True(log.Showed("パートの書き出し…"));
        Assert.Empty(log.Completed);
        Assert.Empty(f.Tasks.Running);
    }

    [Fact]
    public async Task 書き出しを中止できる()
    {
        var (f, vm) = await Separated();
        using var _ = vm;
        var log = new TaskLog(f.Tasks);
        f.Dialogs.SaveResult = Path.Combine(SeparationFixture.Root, "x.wav");
        f.OpenWriteThrows = p =>
        {
            vm.CancelCommand.Execute(null);
            return false;
        };

        await vm.ExportMixAsync();

        Assert.Equal("書き出しを中止しました。", vm.StatusText);
        Assert.Empty(log.Completed);
        Assert.Empty(f.Tasks.Running);
    }

    [Fact]
    public async Task 処理中は書き出さない()
    {
        var f = Ready();
        StemSeparationViewModel? vm = null;
        f.ModelFactory = _ => new FakeStemModel { OnRun = _ => vm!.ExportMixAsync().Wait() };
        vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Empty(f.Dialogs.Errors);
        vm.Dispose();
    }

    // ───────────── フォルダ ─────────────

    [Fact]
    public async Task フォルダを開くは結果があれば結果のフォルダを開く()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();

        vm.OpenFolderCommand.Execute(null);
        Assert.Equal(SeparationFixture.SaveFolder, f.Opened.Single());
        Assert.Contains(SeparationFixture.SaveFolder, f.Directories);   // 無ければ作る

        vm.OpenFolderCommand.Execute(null);   // 2回目はもうある
        Assert.Equal(2, f.Opened.Count);

        var (g, separated) = await Separated();
        using var _ = separated;
        separated.OpenFolderCommand.Execute(null);
        Assert.Equal(Out, g.Opened.Single());
    }

    [Fact]
    public async Task 分離したフォルダを開いて読み込む()
    {
        var (f, vm) = await Separated();
        using var _ = vm;
        var g = new SeparationFixture();
        foreach (var kind in new[] { StemKind.Drums, StemKind.Vocals })
        {
            g.Files[StemPath(Out, kind)] = f.Files[StemPath(Out, kind)];
        }

        using var other = g.CreateViewModel();
        g.Dialogs.FolderResult = Out;
        other.OpenResultCommand.Execute(null);

        Assert.Equal(new[] { "ドラム", "ボーカル" }, other.Stems.Select(s => s.Name));
        Assert.Equal(Out, other.ResultFolder);
    }

    [Fact]
    public void 分離したファイルが無いフォルダは知らせる()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();

        f.Dialogs.FolderResult = null;           // キャンセル
        vm.OpenResultCommand.Execute(null);
        Assert.Empty(f.Dialogs.Errors);

        f.Dialogs.FolderResult = Out;
        vm.OpenResultCommand.Execute(null);
        Assert.Contains("drums.wav", f.Dialogs.Errors.Single());
        Assert.False(vm.HasStems);
    }

    [Fact]
    public void 読み込めないファイルは知らせる()
    {
        var f = new SeparationFixture();
        f.Files[StemPath(Out, StemKind.Bass)] = [1, 2, 3];   // WAV ではない
        using var vm = f.CreateViewModel();
        f.Dialogs.FolderResult = Out;

        vm.OpenResultCommand.Execute(null);

        Assert.Contains("読み込めませんでした", f.Dialogs.Errors.Single());
        Assert.False(vm.HasStems);
        Assert.Null(vm.ResultFolder);
    }

    [Fact]
    public async Task 閉じるとパートの再生を止め二度目は何もしない()
    {
        var (f, vm) = await Separated();
        vm.Dispose();
        vm.Dispose();

        Assert.True(f.Output.Sources.Single().Handle.Disposed);
    }

    [Fact]
    public void 注意文がある()
    {
        Assert.Contains("著作権", StemSeparationViewModel.NoticeText);
        Assert.Contains("商用", StemModelInfo.DownloadConfirmMessage);
    }

    // ───────────── ボーカルのない曲 ─────────────

    private static SeparationFixture ReadyWithVocalGain(float vocalGain)
    {
        var f = Ready();
        f.ModelFactory = _ => new FakeStemModel { StemGain = s => s == 3 ? vocalGain : s + 1 };
        return f;
    }

    private static StemSeparationSettings SavedSettings(SeparationFixture f) =>
        (StemSeparationSettings)f.Settings.Sections[StemSeparationViewModel.SettingsSection];

    [Fact]
    public void ボーカルの扱いははじめ自動判定で3つの選択肢がある()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();

        Assert.Equal(new[] { "自動判定", "あり", "なし（インスト曲）" }, vm.VocalModeOptions.Select(o => o.Name));
        Assert.Equal(new[] { "自動判定", "あり", "なし（インスト曲）" }, vm.VocalModeOptions.Select(o => o.ToString()));
        Assert.Equal(StemVocalMode.Auto, vm.SelectedVocalMode.Mode);
        Assert.True(vm.CanChangeVocalMode);
    }

    [Theory]
    [InlineData(StemVocalMode.Absent, StemVocalMode.Absent)]
    [InlineData(StemVocalMode.Present, StemVocalMode.Present)]
    [InlineData((StemVocalMode)99, StemVocalMode.Auto)]   // 壊れた設定は自動判定
    public void 前回のボーカルの扱いを読み込む(StemVocalMode saved, StemVocalMode expected)
    {
        var f = new SeparationFixture();
        f.Settings.Sections[StemSeparationViewModel.SettingsSection] = new StemSeparationSettings { VocalMode = saved };
        using var vm = f.CreateViewModel();

        Assert.Equal(expected, vm.SelectedVocalMode.Mode);
    }

    [Fact]
    public void ボーカルの扱いを変えると保存し同じ値やnullは無視する()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectedVocalMode = vm.VocalModeOptions[2];
        Assert.Equal(StemVocalMode.Absent, vm.SelectedVocalMode.Mode);
        Assert.Equal(StemVocalMode.Absent, SavedSettings(f).VocalMode);
        Assert.Equal(new[] { nameof(vm.SelectedVocalMode) }, changed);

        changed.Clear();
        vm.SelectedVocalMode = new VocalModeOption(StemVocalMode.Absent);   // 同じ値
        vm.SelectedVocalMode = null!;
        Assert.Empty(changed);
        Assert.Equal(StemVocalMode.Absent, vm.SelectedVocalMode.Mode);
    }

    [Fact]
    public async Task 処理中はボーカルの扱いを変えられない()
    {
        var f = Ready();
        StemSeparationViewModel? vm = null;
        var during = new List<bool>();
        f.ModelFactory = _ => new FakeStemModel
        {
            OnRun = _ =>
            {
                during.Add(vm!.CanChangeVocalMode);
                during.Add(vm.DownloadModelCommand.CanExecute(null));   // 処理中はモデルも取得できない
                vm.SelectedVocalMode = vm.VocalModeOptions[2];
            },
        };
        vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.False(during[0]);
        Assert.False(during[1]);
        Assert.Equal(StemVocalMode.Auto, vm.SelectedVocalMode.Mode);
        Assert.True(vm.CanChangeVocalMode);
        vm.Dispose();
    }

    [Fact]
    public async Task ボーカルなしを選ぶと3つに分けて知らせる()
    {
        var f = ReadyWithVocalGain(4f);
        using var vm = f.CreateViewModel();
        vm.SelectedVocalMode = vm.VocalModeOptions[2];
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(new[] { "ドラム", "ベース", "その他" }, vm.Stems.Select(s => s.Name));
        Assert.Contains("ボーカルなしの曲として", vm.StatusText);
        Assert.False(f.Files.ContainsKey(StemPath(Out, StemKind.Vocals)));
        Assert.Equal("曲_全パート.wav", vm.MixFileName(anySolo: false));
    }

    [Fact]
    public async Task 自動判定でボーカルが見つからなければその他にまとめたと知らせる()
    {
        var f = ReadyWithVocalGain(0f);
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(new[] { "ドラム", "ベース", "その他" }, vm.Stems.Select(s => s.Name));
        Assert.Contains("ボーカルは見つからなかったので", vm.StatusText);
    }

    [Fact]
    public async Task 自動判定でボーカルがあれば4つのまま説明を足さない()
    {
        var f = ReadyWithVocalGain(4f);
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(4, vm.Stems.Count);
        Assert.EndsWith("かかりました、計算：CPU）。", vm.StatusText);
    }

    /// <summary>判定条件網羅：まとめたか × ボーカルの扱い（switch の3つの分かれ道）。</summary>
    [Theory]
    [InlineData(false, StemVocalMode.Auto, "")]
    [InlineData(false, StemVocalMode.Absent, "")]
    [InlineData(true, StemVocalMode.Auto, "ボーカルは見つからなかったので、その他にまとめました。")]
    [InlineData(true, StemVocalMode.Absent, "ボーカルなしの曲として、ドラム・ベース・その他の3つに分けました。")]
    [InlineData(true, StemVocalMode.Present, "ボーカルなしの曲として、ドラム・ベース・その他の3つに分けました。")]
    public void まとめたときの説明(bool merged, StemVocalMode mode, string expected)
    {
        Assert.Equal(expected, StemSeparationViewModel.MergedNote(mode, merged));
    }

    [Fact]
    public async Task 前に3つで分けたフォルダも開ける()
    {
        var f = ReadyWithVocalGain(4f);
        using (var first = f.CreateViewModel())
        {
            first.SelectedVocalMode = first.VocalModeOptions[2];
            first.SetSource(SeparationFixture.Song);
            await first.SeparateAsync();
        }

        using var vm = f.CreateViewModel();
        f.Dialogs.FolderResult = Out;
        vm.OpenResultCommand.Execute(null);

        Assert.Equal(new[] { "ドラム", "ベース", "その他" }, vm.Stems.Select(s => s.Name));
    }
}
