using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>
/// 6パート分離（「その他」からギター・ピアノを分ける。htdemucs_6s）のテスト。
/// パートの種類・分ける細かさ・モデルの情報・取得・振り分け・分離・画面の状態を確かめる。
/// </summary>
public class SixStemTests
{
    private static readonly string Out = Path.Combine(SeparationFixture.SaveFolder, "曲");

    private static string StemPath(string folder, StemKind kind) => Path.Combine(folder, StemKinds.FileName(kind));

    private static string Temp(string folder) => Path.Combine(folder, StemSeparationService.MergedTempFileName);

    /// <summary>6パートのモデル（ボーカルの倍率だけ変えられる。ほかはパート番号＋1 倍）を使い、曲とモデルを用意する。</summary>
    private static SeparationFixture SixReady(float vocalGain = 4f, int frames = 300)
    {
        var f = new SeparationFixture();
        f.InstallSixModel();
        f.AddSong(SeparationFixture.Song, frames);
        f.ModelFactory = _ => new FakeStemModel(stemCount: 6) { StemGain = s => s == 3 ? vocalGain : s + 1 };
        return f;
    }

    private static StemSeparationSettings SavedSettings(SeparationFixture f) =>
        (StemSeparationSettings)f.Settings.Sections[StemSeparationViewModel.SettingsSection];

    /// <summary>区間1つ分（パート 0～stems-1 の順）を書く。値はパート番号＋1 を基準にした列。</summary>
    private static void WriteSegment(IStemSink sink, int stems, int frames, float vocalGain = 4f)
    {
        for (int s = 0; s < stems; s++)
        {
            float gain = s == 3 ? vocalGain : s + 1;
            float[] left = Enumerable.Range(0, frames).Select(i => (i + 1) * gain).ToArray();
            float[] right = left.Select(v => -v).ToArray();
            sink.Write(s, left, right);
        }
    }

    // ───────────── パートの種類 ─────────────

    [Fact]
    public void 六パートの並びと名前とファイル名()
    {
        Assert.Equal(
            new[] { StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Vocals, StemKind.Guitar, StemKind.Piano },
            StemKinds.Six);
        Assert.Equal(new[] { "ドラム", "ベース", "その他", "ボーカル", "ギター", "ピアノ" }, StemKinds.Six.Select(StemKinds.DisplayName));
        Assert.Equal(
            new[] { "drums.wav", "bass.wav", "other.wav", "vocals.wav", "guitar.wav", "piano.wav" },
            StemKinds.Six.Select(StemKinds.FileName));
        Assert.Equal(StemKinds.All, StemKinds.Six.Take(4));   // 先頭4つは 4パート版と同じ順
        Assert.Throws<ArgumentOutOfRangeException>(() => StemKinds.DisplayName((StemKind)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => StemKinds.FileName((StemKind)99));
    }

    // ───────────── 分ける細かさとモデルの情報 ─────────────

    [Fact]
    public void 細かさの選択肢と名前と使うモデル()
    {
        Assert.Equal(new[] { StemLayout.Four, StemLayout.Six }, StemLayouts.All);
        Assert.Equal("4パート", StemLayouts.DisplayName(StemLayout.Four));
        Assert.Equal("6パート（ギター・ピアノも分ける）", StemLayouts.DisplayName(StemLayout.Six));
        Assert.Same(StemModelInfo.Four, StemLayouts.Spec(StemLayout.Four));
        Assert.Same(StemModelInfo.Six, StemLayouts.Spec(StemLayout.Six));
        Assert.Throws<ArgumentOutOfRangeException>(() => StemLayouts.DisplayName((StemLayout)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => StemLayouts.Spec((StemLayout)99));

        var option = new StemLayoutOption(StemLayout.Six);
        Assert.Equal("6パート（ギター・ピアノも分ける）", option.Name);
        Assert.Equal(option.Name, option.ToString());
    }

    [Fact]
    public void 四パート版の情報はこれまでの定数と同じ()
    {
        StemModelSpec four = StemModelInfo.Four;
        Assert.Equal(StemLayout.Four, four.Layout);
        Assert.Equal(StemModelInfo.DisplayName, four.DisplayName);
        Assert.Equal(StemModelInfo.DownloadUrl, four.DownloadUrl);
        Assert.Equal(StemModelInfo.FileName, four.FileName);
        Assert.Equal(StemKinds.All, four.Kinds);
        Assert.Equal(StemModelInfo.StemCount, four.StemCount);
        Assert.Equal(StemModelInfo.DownloadConfirmMessage, four.DownloadConfirmMessage);
    }

    [Fact]
    public void 六パート版の情報()
    {
        StemModelSpec six = StemModelInfo.Six;
        Assert.Equal(StemLayout.Six, six.Layout);
        Assert.Equal(6, six.StemCount);
        Assert.Equal(StemKinds.Six, six.Kinds);
        Assert.StartsWith("https://huggingface.co/StemSplitio/htdemucs-6s-onnx/", six.DownloadUrl);
        Assert.EndsWith(six.FileName, six.DownloadUrl);
        Assert.NotEqual(StemModelInfo.FileName, six.FileName);   // 4パート版と別のファイルに置く
        Assert.Contains(six.DisplayName, six.DownloadConfirmMessage);
        Assert.Contains(StemModelInfo.LicenseNoticeText, six.DownloadConfirmMessage);
        Assert.Contains("商用", six.DownloadConfirmMessage);
    }

    [Fact]
    public void モデルの場所は細かさごとに分かれる()
    {
        StemSeparationDependencies deps = new SeparationFixture().Deps;
        Assert.Equal(Path.Combine(SeparationFixture.ModelFolder, StemModelInfo.SixFileName), deps.ModelPathFor(StemModelInfo.Six));
        Assert.Equal(deps.ModelPathFor(StemModelInfo.Four), deps.ModelPath);
        Assert.Throws<ArgumentNullException>(() => deps.ModelPathFor(null!));
    }

    // ───────────── 取得 ─────────────

    [Fact]
    public async Task 六パート版を取得すると六パートのモデルとして確かめて別の名前で置く()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(new byte[StemModelInfo.MinBytes])) };
        var downloader = new StemModelDownloader(f.Deps, StemModelInfo.Six);
        Assert.Same(StemModelInfo.Six, downloader.Spec);
        Assert.False(downloader.IsInstalled);

        await downloader.DownloadAsync(StemModelInfo.SixDownloadUrl, null, CancellationToken.None);

        Assert.True(downloader.IsInstalled);
        Assert.Equal(new[] { (f.SixModelPath + ".part", f.SixModelPath) }, f.Moves);
        Assert.Equal(new[] { 6 }, f.OpenedModelStems);
        Assert.False(f.Files.ContainsKey(f.ModelPath));   // 4パート版には触らない
        Assert.False(new StemModelDownloader(f.Deps).IsInstalled);
    }

    [Fact]
    public void 取得するモデルを省略すると四パート版()
    {
        var f = new SeparationFixture();
        f.InstallModel();
        var downloader = new StemModelDownloader(f.Deps);
        Assert.Same(StemModelInfo.Four, downloader.Spec);
        Assert.True(downloader.IsInstalled);
        Assert.False(new StemModelDownloader(f.Deps, StemModelInfo.Six).IsInstalled);
    }

    // ───────────── 振り分け（6パート） ─────────────

    [Fact]
    public void 六パートの書き込み先の数とまとめる番号()
    {
        Assert.Equal(6, VocalMergeSink.OutputCount(StemVocalMode.Present, 6));
        Assert.Equal(5, VocalMergeSink.OutputCount(StemVocalMode.Absent, 6));
        Assert.Equal(7, VocalMergeSink.OutputCount(StemVocalMode.Auto, 6));
        Assert.Equal(-1, VocalMergeSink.MergedIndex(StemVocalMode.Present, 6));
        Assert.Equal(2, VocalMergeSink.MergedIndex(StemVocalMode.Absent, 6));
        Assert.Equal(6, VocalMergeSink.MergedIndex(StemVocalMode.Auto, 6));
    }

    [Fact]
    public void ボーカルまでないパート数は使えない()
    {
        Assert.Equal(4, VocalMergeSink.MinStemCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => VocalMergeSink.OutputCount(StemVocalMode.Present, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => VocalMergeSink.MergedIndex(StemVocalMode.Present, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VocalMergeSink(new RecordingSink(), StemVocalMode.Present, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => VocalMergeSink.OutputCount((StemVocalMode)99, 6));
        Assert.Throws<ArgumentOutOfRangeException>(() => VocalMergeSink.MergedIndex((StemVocalMode)99, 6));
    }

    [Fact]
    public void 六パートでありならそのまま0から5へ書く()
    {
        var inner = new RecordingSink();
        var sink = new VocalMergeSink(inner, StemVocalMode.Present, 6);

        WriteSegment(sink, 6, 3);

        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, inner.Stems.Keys.Order());
        Assert.Equal(new[] { 5f, 10f, 15f }, inner.Stems[4].Left);   // ギター＝5 倍
        Assert.Equal(new[] { 6f, 12f, 18f }, inner.Stems[5].Left);   // ピアノ＝6 倍
        Assert.True(sink.VocalEnergy > 0);
    }

    /// <summary>
    /// 判定条件・条件網羅：「なし」かつ「ボーカルより後」のときだけ1つ前へ詰める。
    /// なし×後（ギター・ピアノ）＝詰める、なし×前（ドラム・ベース）＝そのまま、自動×後＝そのまま。
    /// </summary>
    [Fact]
    public void 六パートでなしならその他にボーカルを足しギターとピアノを1つ前へ詰める()
    {
        var inner = new RecordingSink();
        var sink = new VocalMergeSink(inner, StemVocalMode.Absent, 6);

        WriteSegment(sink, 6, 3);

        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, inner.Stems.Keys.Order());
        Assert.Equal(new[] { 1f, 2f, 3f }, inner.Stems[0].Left);      // ドラム
        Assert.Equal(new[] { 2f, 4f, 6f }, inner.Stems[1].Left);      // ベース
        Assert.Equal(new[] { 7f, 14f, 21f }, inner.Stems[2].Left);    // その他 3 倍＋ボーカル 4 倍
        Assert.Equal(new[] { -7f, -14f, -21f }, inner.Stems[2].Right);
        Assert.Equal(new[] { 5f, 10f, 15f }, inner.Stems[3].Left);    // ギター
        Assert.Equal(new[] { 6f, 12f, 18f }, inner.Stems[4].Left);    // ピアノ
    }

    [Fact]
    public void 六パートで自動ならそのまま書きまとめた分を6へ書く()
    {
        var inner = new RecordingSink();
        var sink = new VocalMergeSink(inner, StemVocalMode.Auto, 6);

        WriteSegment(sink, 6, 3, vocalGain: 0f);

        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6 }, inner.Stems.Keys.Order());
        Assert.Equal(new[] { 5f, 10f, 15f }, inner.Stems[4].Left);    // ギターは詰めない
        Assert.Equal(new[] { 3f, 6f, 9f }, inner.Stems[6].Left);      // その他＋ボーカル（無音）
        Assert.Equal(0, sink.VocalEnergy);
        Assert.True(sink.TotalEnergy > 0);
    }

    // ───────────── 分離 ─────────────

    [Fact]
    public void 六パートで分離すると6つのWAVを保存し六パートのモデルを開く()
    {
        var f = SixReady();
        using var service = new StemSeparationService(f.Deps);

        StemSeparationResult result = service.Separate(
            SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Present, StemLayout.Six);

        Assert.False(result.VocalsMerged);
        Assert.Equal(StemKinds.Six, result.Files.Select(x => x.Kind));
        Assert.Equal(new[] { f.SixModelPath }, f.OpenedModels);
        Assert.Equal(new[] { 6 }, f.OpenedModelStems);
        float[] song = SeparationFixture.MakeStereo(300);
        Assert.Equal(song[201] * 5, SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Guitar)])[201], 4);
        Assert.Equal(song[201] * 6, SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Piano)])[201], 4);
    }

    [Fact]
    public void 六パートでボーカルなしならボーカル以外の5つにする()
    {
        var f = SixReady();
        using var service = new StemSeparationService(f.Deps);

        StemSeparationResult result = service.Separate(
            SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Absent, StemLayout.Six);

        Assert.True(result.VocalsMerged);
        Assert.Equal(new[] { StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Guitar, StemKind.Piano }, result.Files.Select(x => x.Kind));
        Assert.False(f.Files.ContainsKey(StemPath(Out, StemKind.Vocals)));
        float[] song = SeparationFixture.MakeStereo(300);
        Assert.Equal(song[201] * 7, SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Other)])[201], 4);
        Assert.Equal(song[201] * 5, SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Guitar)])[201], 4);
        Assert.Equal(song[201] * 6, SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Piano)])[201], 4);
    }

    [Fact]
    public void 六パートの自動判定でボーカルがとても小さければその他にまとめて5つにする()
    {
        var f = SixReady(vocalGain: 0.01f);
        using var service = new StemSeparationService(f.Deps);

        StemSeparationResult result = service.Separate(
            SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Auto, StemLayout.Six);

        Assert.True(result.VocalsMerged);
        Assert.Equal(new[] { StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Guitar, StemKind.Piano }, result.Files.Select(x => x.Kind));
        Assert.Equal(new[] { (Temp(Out), StemPath(Out, StemKind.Other)) }, f.Moves);
        Assert.False(f.Files.ContainsKey(StemPath(Out, StemKind.Vocals)));
        float[] song = SeparationFixture.MakeStereo(300);
        Assert.Equal(song[201] * 3.01f, SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Other)])[201], 4);
        Assert.Equal(song[201] * 5, SeparationFixture.ReadWav(f.Files[StemPath(Out, StemKind.Guitar)])[201], 4);
    }

    [Fact]
    public void 六パートの自動判定でボーカルが大きければ6つのまま()
    {
        var f = SixReady(vocalGain: 4f);
        using var service = new StemSeparationService(f.Deps);

        StemSeparationResult result = service.Separate(
            SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Auto, StemLayout.Six);

        Assert.False(result.VocalsMerged);
        Assert.Equal(StemKinds.Six, result.Files.Select(x => x.Kind));
        Assert.Contains(Temp(Out), f.Deleted);
    }

    [Fact]
    public void 六パートで失敗したら書きかけの6つを消す()
    {
        var f = SixReady();
        f.ModelFactory = _ => new FakeStemModel(stemCount: 6) { ThrowOnRun = new InvalidOperationException("失敗") };
        using var service = new StemSeparationService(f.Deps);

        Assert.Throws<InvalidOperationException>(() => service.Separate(
            SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Present, StemLayout.Six));

        Assert.All(StemKinds.Six, k => Assert.Contains(StemPath(Out, k), f.Deleted));
    }

    /// <summary>
    /// 判定条件・条件網羅（モデルを使い回すか）：開いていない／開いていて同じ／開いていて違う。
    /// 違うときは前のモデルを閉じてから開く（2つ同時にメモリへ置かない）。
    /// </summary>
    [Fact]
    public void 細かさを変えると前のモデルを閉じて開き直し同じなら使い回す()
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.InstallSixModel();
        f.AddSong(SeparationFixture.Song, 100);
        var models = new List<FakeStemModel>();
        f.ModelFactory = path =>
        {
            var model = new FakeStemModel(stemCount: path == f.SixModelPath ? 6 : 4);
            models.Add(model);
            return model;
        };
        using var service = new StemSeparationService(f.Deps);

        service.Separate(SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Present, StemLayout.Four);
        service.Separate(SeparationFixture.Song, Out + "2", null, CancellationToken.None, StemVocalMode.Present, StemLayout.Six);
        service.Separate(SeparationFixture.Song, Out + "3", null, CancellationToken.None, StemVocalMode.Present, StemLayout.Six);

        Assert.Equal(new[] { f.ModelPath, f.SixModelPath }, f.OpenedModels);
        Assert.Equal(new[] { 4, 6 }, f.OpenedModelStems);
        Assert.True(models[0].Disposed);
        Assert.False(models[1].Disposed);

        service.Dispose();
        Assert.True(models[1].Disposed);
    }

    [Fact]
    public void 開けなかったモデルは覚えず次にまた開く()
    {
        var f = SixReady();
        int calls = 0;
        f.ModelFactory = _ => ++calls == 1 ? throw new InvalidDataException("壊れています") : new FakeStemModel(stemCount: 6);
        using var service = new StemSeparationService(f.Deps);

        Assert.Throws<StemModelLoadException>(() => service.Separate(
            SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Present, StemLayout.Six));
        StemSeparationResult result = service.Separate(
            SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Present, StemLayout.Six);

        Assert.Equal(6, result.Files.Count);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void 細かさの値がおかしければ例外()
    {
        var f = SixReady();
        using var service = new StemSeparationService(f.Deps);
        Assert.Throws<ArgumentOutOfRangeException>(() => service.Separate(
            SeparationFixture.Song, Out, null, CancellationToken.None, StemVocalMode.Present, (StemLayout)99));
        Assert.Empty(f.OpenedModels);
    }

    [Fact]
    public void 分離済みのフォルダからギターとピアノも探す()
    {
        var f = new SeparationFixture();
        f.Files[StemPath(Out, StemKind.Drums)] = new byte[1];
        f.Files[StemPath(Out, StemKind.Guitar)] = new byte[1];
        f.Files[StemPath(Out, StemKind.Piano)] = new byte[1];
        using var service = new StemSeparationService(f.Deps);

        Assert.Equal(new[] { StemKind.Drums, StemKind.Guitar, StemKind.Piano }, service.FindStemFiles(Out).Select(x => x.Kind));
    }

    // ───────────── 画面の状態 ─────────────

    [Fact]
    public void 細かさははじめ四パートで2つの選択肢がある()
    {
        var f = new SeparationFixture();
        using var vm = f.CreateViewModel();

        Assert.Equal(new[] { "4パート", "6パート（ギター・ピアノも分ける）" }, vm.LayoutOptions.Select(o => o.Name));
        Assert.Equal(StemLayout.Four, vm.SelectedLayout.Layout);
        Assert.True(vm.CanChangeLayout);
        Assert.Contains(StemModelInfo.DisplayName, vm.ModelStatusText);
    }

    [Theory]
    [InlineData(StemLayout.Six, StemLayout.Six)]
    [InlineData(StemLayout.Four, StemLayout.Four)]
    [InlineData((StemLayout)99, StemLayout.Four)]   // 壊れた設定は 4パート
    public void 前回の細かさを読み込む(StemLayout saved, StemLayout expected)
    {
        var f = new SeparationFixture();
        f.Settings.Sections[StemSeparationViewModel.SettingsSection] = new StemSeparationSettings { Layout = saved };
        using var vm = f.CreateViewModel();

        Assert.Equal(expected, vm.SelectedLayout.Layout);
    }

    [Fact]
    public void 細かさを変えると保存しモデルの状態も変わり同じ値やnullは無視する()
    {
        var f = new SeparationFixture();
        f.InstallModel();   // 4パート版だけ取得済み
        using var vm = f.CreateViewModel();
        Assert.True(vm.IsModelInstalled);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectedLayout = vm.LayoutOptions[1];

        Assert.Equal(StemLayout.Six, vm.SelectedLayout.Layout);
        Assert.Equal(StemLayout.Six, SavedSettings(f).Layout);
        Assert.False(vm.IsModelInstalled);
        Assert.Contains(StemModelInfo.SixDisplayName, vm.ModelStatusText);
        Assert.Contains("未取得", vm.ModelStatusText);
        Assert.True(vm.DownloadModelCommand.CanExecute(null));
        Assert.Contains(nameof(vm.SelectedLayout), changed);
        Assert.Contains(nameof(vm.IsModelInstalled), changed);
        Assert.Contains(nameof(vm.ModelStatusText), changed);

        changed.Clear();
        vm.SelectedLayout = new StemLayoutOption(StemLayout.Six);   // 同じ値
        vm.SelectedLayout = null!;
        Assert.Empty(changed);
        Assert.Equal(StemLayout.Six, vm.SelectedLayout.Layout);
    }

    [Fact]
    public async Task 処理中は細かさを変えられない()
    {
        var f = SixReady();
        f.Settings.Sections[StemSeparationViewModel.SettingsSection] = new StemSeparationSettings { Layout = StemLayout.Six };
        StemSeparationViewModel? vm = null;
        var during = new List<bool>();
        f.ModelFactory = _ => new FakeStemModel(stemCount: 6)
        {
            OnRun = _ =>
            {
                during.Add(vm!.CanChangeLayout);
                vm.SelectedLayout = vm.LayoutOptions[0];
            },
        };
        vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.False(during[0]);
        Assert.Equal(StemLayout.Six, vm.SelectedLayout.Layout);
        Assert.True(vm.CanChangeLayout);
        vm.Dispose();
    }

    [Fact]
    public async Task 六パートを選ぶと六パート版を確認してから取得して6つに分ける()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(new byte[StemModelInfo.MinBytes])) };
        f.AddSong(SeparationFixture.Song, 100);
        f.ModelFactory = _ => new FakeStemModel(stemCount: 6);
        using var vm = f.CreateViewModel();
        vm.SelectedLayout = vm.LayoutOptions[1];
        vm.SelectedVocalMode = vm.VocalModeOptions[1];   // あり
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(StemModelInfo.Six.DownloadConfirmMessage, f.Dialogs.ConfirmMessages.Single());
        Assert.True(f.Files.ContainsKey(f.SixModelPath));
        Assert.False(f.Files.ContainsKey(f.ModelPath));
        Assert.True(vm.IsModelInstalled);
        Assert.Equal(new[] { "ドラム", "ベース", "その他", "ボーカル", "ギター", "ピアノ" }, vm.Stems.Select(s => s.Name));
    }

    [Fact]
    public async Task 六パート版のモデルが壊れていたら六パート版のファイルを消す()
    {
        var f = SixReady();
        f.InstallModel();
        f.Settings.Sections[StemSeparationViewModel.SettingsSection] = new StemSeparationSettings { Layout = StemLayout.Six };
        f.ModelFactory = _ => throw new InvalidDataException("壊れています");
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Contains(f.SixModelPath, f.Deleted);
        Assert.DoesNotContain(f.ModelPath, f.Deleted);
        Assert.False(vm.IsModelInstalled);
    }

    [Fact]
    public async Task 六パートでボーカルなしを選ぶと5つに分けて知らせる()
    {
        var f = SixReady();
        f.Settings.Sections[StemSeparationViewModel.SettingsSection] =
            new StemSeparationSettings { Layout = StemLayout.Six, VocalMode = StemVocalMode.Absent };
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(new[] { "ドラム", "ベース", "その他", "ギター", "ピアノ" }, vm.Stems.Select(s => s.Name));
        Assert.EndsWith("ボーカルなしの曲として、ドラム・ベース・その他・ギター・ピアノの5つに分けました。", vm.StatusText);
    }

    /// <summary>
    /// 説明文の決め方（まとめたか × ボーカルの扱い × 細かさ）の判定条件・条件網羅。
    /// </summary>
    [Theory]
    [InlineData(false, StemVocalMode.Absent, StemLayout.Six, "")]
    [InlineData(true, StemVocalMode.Auto, StemLayout.Six, "ボーカルは見つからなかったので、その他にまとめました。")]
    [InlineData(true, StemVocalMode.Auto, StemLayout.Four, "ボーカルは見つからなかったので、その他にまとめました。")]
    [InlineData(true, StemVocalMode.Absent, StemLayout.Six, "ボーカルなしの曲として、ドラム・ベース・その他・ギター・ピアノの5つに分けました。")]
    [InlineData(true, StemVocalMode.Absent, StemLayout.Four, "ボーカルなしの曲として、ドラム・ベース・その他の3つに分けました。")]
    public void まとめたときの説明(bool merged, StemVocalMode mode, StemLayout layout, string expected)
    {
        Assert.Equal(expected, StemSeparationViewModel.MergedNote(mode, merged, layout));
    }

    [Fact]
    public void フォルダに分離したファイルがなければ6つの名前を挙げて知らせる()
    {
        var f = new SeparationFixture();
        f.Dialogs.FolderResult = Out;
        using var vm = f.CreateViewModel();

        vm.OpenResultCommand.Execute(null);

        Assert.Contains("guitar.wav・piano.wav", f.Dialogs.Errors.Single());
    }
}
