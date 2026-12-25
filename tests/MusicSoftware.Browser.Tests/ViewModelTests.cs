using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Library;
using MusicSoftware.Browser.Preview;
using MusicSoftware.Browser.Tests.Fakes;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Browser.Tests;

/// <summary>一覧の1行（AssetItemViewModel）。</summary>
public class AssetItemViewModelTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData(1.5, "0:01.5")]
    [InlineData(59.96, "0:59.9")]
    [InlineData(125.25, "2:05.2")]
    public void FormatDuration(double? seconds, string expected) =>
        Assert.Equal(expected, AssetItemViewModel.FormatDuration(seconds is double s ? TimeSpan.FromSeconds(s) : null));

    /// <summary>種類の手直しは「音声」かつ「手直しも音声」のときだけ効く（条件網羅）。</summary>
    [Theory]
    [InlineData(AssetKind.Loop, AssetKind.OneShot, AssetKind.OneShot)]
    [InlineData(AssetKind.Loop, null, AssetKind.Loop)]
    [InlineData(AssetKind.Loop, AssetKind.SynthPreset, AssetKind.Loop)]
    [InlineData(AssetKind.SynthPreset, AssetKind.Loop, AssetKind.SynthPreset)]
    public void Refresh_KindOverride(AssetKind detected, AssetKind? overrideKind, AssetKind expected)
    {
        var library = new AssetLibrary(new AssetLibraryData());
        library.SetKindOverride("k", overrideKind);
        var vm = new AssetItemViewModel(new AssetItem("k", detected, "n", "s"), library);
        Assert.Equal(expected, vm.Kind);
        Assert.Equal(AssetKinds.DisplayName(expected), vm.KindText);
    }

    [Fact]
    public void Refresh_TagsFavoriteAndTexts()
    {
        var library = new AssetLibrary(new AssetLibraryData());
        library.SetTags("k", new[] { "どらむ", "夜" });
        library.SetFavorite("k", true);
        var item = new AssetItem("k", AssetKind.OneShot, "kick", "内蔵ドラム", "/k.wav", TimeSpan.FromSeconds(0.5), 120, new[] { "ドラム" }, null);

        var vm = new AssetItemViewModel(item, library);

        // 自動のタグと同じもの（ひらがな・カタカナの違いだけ）はまとめる
        Assert.Equal(new[] { "ドラム", "夜" }, vm.Tags);
        Assert.Equal("ドラム, 夜", vm.TagsText);
        Assert.Equal("★", vm.FavoriteMark);
        Assert.True(vm.IsFavorite);
        Assert.Equal("120", vm.BpmText);
        Assert.Equal("0:00.5", vm.DurationText);
        Assert.Equal("内蔵ドラム", vm.SourceName);
        Assert.True(vm.IsAudio);
        // BPM も渡す（シーケンサーが曲のテンポに合わせるのに使う。Issue #166）
        Assert.Equal(new AssetReference(AssetKind.OneShot, "kick", "/k.wav", null, Bpm: 120), vm.ToReference());

        library.SetFavorite("k", false);
        vm.Refresh(library);
        Assert.Equal("", vm.FavoriteMark);
        Assert.Equal("", new AssetItemViewModel(new AssetItem("x", AssetKind.Loop, "x", "s"), library).BpmText);
        Assert.Throws<ArgumentNullException>(() => new AssetItemViewModel(null!, library));
        Assert.Throws<ArgumentNullException>(() => vm.Refresh(null!));
    }
}

/// <summary>素材ブラウザの画面（BrowserViewModel）。</summary>
public class BrowserViewModelTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeServices _fakes = new();
    private readonly AssetLoadRouter _router;
    private readonly FakeTarget _synth = new("synth", k => k == AssetKind.SynthPreset ? "シンセで使う" : null);
    private readonly FakeTarget _sampler = new("sampler", k => AssetKinds.IsAudio(k) || k == AssetKind.SamplerKit ? "サンプラーへ" : null);
    private readonly FakeInfoReader _reader = new();
    private readonly FakeOpener _opener = new();
    private readonly AssetLibrary _library;

    public BrowserViewModelTests()
    {
        _router = new AssetLoadRouter(_fakes.Navigator);
        _router.RegisterModule(_synth);
        _router.RegisterModule(_sampler);
        _synth.Assets.Add(new AssetReference(AssetKind.SynthPreset, "ベース", null, "ベース"));
        _sampler.Assets.Add(new AssetReference(AssetKind.SamplerKit, "キット1", null, "サンプラー: キット1 (パッド)"));
        _library = new AssetLibrary(new AssetLibraryStore(Path.Combine(_dir.Path, "store")));
        _dir.File("rec/kick.wav");
        _dir.File("rec/groove loop.wav");
        _reader.Durations["kick.wav"] = TimeSpan.FromSeconds(0.4);
        _reader.Durations["groove loop.wav"] = TimeSpan.FromSeconds(4);
    }

    public void Dispose() => _dir.Dispose();

    private BrowserServices Services(Func<Func<AudioCatalog>, Task<AudioCatalog>>? run = null) => new()
    {
        Router = _router,
        Library = _library,
        Builder = new AudioCatalogBuilder(_reader),
        Previewer = new AssetPreviewer(_fakes.AudioOutput, _fakes.Instruments, _opener),
        BuiltInFolders = new[] { new AssetFolder("録音", Path.Combine(_dir.Path, "rec"), true) },
        Dialogs = _fakes.Dialogs,
        Status = _fakes.Status,
        Logger = _fakes.Logger,
        RunInBackground = run ?? (work => Task.FromResult(work())),
    };

    private async Task<BrowserViewModel> CreateScanned(BrowserSettings? settings = null)
    {
        var vm = new BrowserViewModel(Services(), settings);
        await vm.ActivateAsync();
        return vm;
    }

    private static AssetItemViewModel Find(BrowserViewModel vm, string name) => vm.Items.Single(i => i.Name == name);

    [Fact]
    public async Task Activate_ScansOnceAndListsEverything()
    {
        BrowserViewModel vm = await CreateScanned();

        Assert.Equal(new[] { "groove loop", "kick", "キット1", "ベース" }, vm.Items.Select(i => i.Name).ToArray());
        Assert.Equal("4 / 4 件", vm.CountText);
        Assert.Equal(AssetKind.OneShot, Find(vm, "kick").Kind);
        Assert.Equal(AssetKind.Loop, Find(vm, "groove loop").Kind);
        Assert.Equal("偽synth", Find(vm, "ベース").SourceName);
        Assert.Contains("素材を 4 件見つけました", _fakes.Status.Messages);
        Assert.Single(vm.BuiltInFolderTexts);
        Assert.False(vm.IsScanning);

        // 長さを控えたので、2回目は調べない
        int calls = _reader.Calls.Count;
        await vm.ActivateAsync();
        await vm.RescanAsync();
        Assert.Equal(calls, _reader.Calls.Count);
    }

    [Fact]
    public async Task Rescan_ProviderFailureIsLoggedAndOthersShown()
    {
        _synth.ListError = new InvalidOperationException("x");
        BrowserViewModel vm = await CreateScanned();
        Assert.Equal(3, vm.Items.Count);
        Assert.Contains(_fakes.Logger.Messages, m => m.Contains("偽synth", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rescan_BackgroundFailureIsReported()
    {
        var vm = new BrowserViewModel(Services(_ => Task.FromException<AudioCatalog>(new IOException("x"))));
        await vm.RescanAsync();
        Assert.Contains("素材の一覧を作れませんでした（ログを確認してください）", _fakes.Status.Messages);
        Assert.False(vm.IsScanning);
        Assert.True(vm.RescanCommand.CanExecute(null));
    }

    [Fact]
    public async Task Rescan_WhileScanning_IsIgnored_AndTruncationReported()
    {
        var gate = new TaskCompletionSource<AudioCatalog>();
        var vm = new BrowserViewModel(Services(_ => gate.Task));
        Task first = vm.RescanAsync();

        Assert.True(vm.IsScanning);
        Assert.False(vm.RescanCommand.CanExecute(null));
        Assert.False(vm.AddFolderCommand.CanExecute(null));
        await vm.RescanAsync();

        gate.SetResult(new AudioCatalog(Array.Empty<AssetItem>(), Array.Empty<DurationUpdate>(), new[] { "大きい" }));
        await first;
        Assert.Contains(_fakes.Status.Messages, m => m.Contains("大きい", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Filters_TextKindFavoriteTagsAndClear()
    {
        BrowserViewModel vm = await CreateScanned();
        vm.SelectedItem = Find(vm, "kick");
        vm.EditTagsText = "ドラム 低音";
        vm.ApplyTagsCommand.Execute(null);
        vm.ToggleFavoriteCommand.Execute(null);

        Assert.Equal(new[] { "ドラム", "低音" }, vm.TagFilters.Select(t => t.Name).ToArray());
        Assert.Equal("ドラム, 低音", vm.EditTagsText);

        vm.SearchText = "キット";
        Assert.Equal(new[] { "キット1" }, vm.Items.Select(i => i.Name).ToArray());
        Assert.Null(vm.SelectedItem);
        vm.SearchText = null!;
        Assert.Equal("", vm.SearchText);

        vm.KindFilter = BrowserViewModel.KindFilters.Single(c => c.Kind == AssetKind.SynthPreset);
        Assert.Equal(new[] { "ベース" }, vm.Items.Select(i => i.Name).ToArray());
        vm.KindFilter = null!;
        Assert.Equal(AssetKind.SynthPreset, vm.KindFilter.Kind);
        vm.KindFilter = BrowserViewModel.KindFilters[0];

        vm.FavoritesOnly = true;
        Assert.Equal(new[] { "kick" }, vm.Items.Select(i => i.Name).ToArray());
        vm.FavoritesOnly = false;

        vm.TagFilters.Single(t => t.Name == "低音").IsChecked = true;
        Assert.Equal(new[] { "kick" }, vm.Items.Select(i => i.Name).ToArray());
        Assert.Equal(new[] { "低音" }, vm.CurrentQuery.RequiredTags);

        vm.SearchText = "zzz";
        vm.FavoritesOnly = true;
        vm.ClearFiltersCommand.Execute(null);
        Assert.Equal(4, vm.Items.Count);
        Assert.All(vm.TagFilters, t => Assert.False(t.IsChecked));
        Assert.Equal(AssetQuery(vm), (string.Empty, (AssetKind?)null, false));

        // チェックしたタグは一覧を作り直しても残る
        vm.TagFilters[0].IsChecked = true;
        await vm.RescanAsync();
        Assert.True(vm.TagFilters[0].IsChecked);

        static (string, AssetKind?, bool) AssetQuery(BrowserViewModel v) => (v.SearchText, v.KindFilter.Kind, v.FavoritesOnly);
    }

    /// <summary>
    /// 一覧が空のときの案内（Issue #190）：まだ探していない・探している最中・素材なし（フォルダを追加）・絞り込みで 0 件（絞り込みを外す）・表示中あり。
    /// 判定の網羅は Core の EmptyListHintsTests、ここは画面の値とボタンのつなぎを確かめる。
    /// </summary>
    [Fact]
    public async Task EmptyHint_FollowsScanAndFilters()
    {
        var gate = new TaskCompletionSource<AudioCatalog>();
        var vm = new BrowserViewModel(Services(work => gate.Task.ContinueWith(_ => work(), TaskScheduler.Default)));
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        // まだ一度も探していない・探している最中は「探しています」
        Assert.Same(EmptyListHints.AssetsScanning, vm.EmptyHint);
        Task scan = vm.RescanAsync();
        Assert.Same(EmptyListHints.AssetsScanning, vm.EmptyHint);
        gate.SetResult(null!);
        await scan;
        Assert.Null(vm.EmptyHint);
        Assert.Contains(nameof(BrowserViewModel.EmptyHint), changed);
        Assert.False(vm.IsFiltered);

        // 絞り込みで 0 件 → 「絞り込みを外す」。ボタンで絞り込みが外れて一覧が戻る
        vm.SearchText = "zzz";
        Assert.True(vm.IsFiltered);
        Assert.Empty(vm.Items);
        Assert.Same(EmptyListHints.AssetsFilteredOut, vm.EmptyHint);
        vm.EmptyHintCommand.Execute(null);
        Assert.Equal("", vm.SearchText);
        Assert.Equal(4, vm.Items.Count);
        Assert.Null(vm.EmptyHint);

        // 種類・お気に入り・タグでも絞り込み中になる
        vm.KindFilter = BrowserViewModel.KindFilters.Single(c => c.Kind == AssetKind.SynthPreset);
        Assert.True(vm.IsFiltered);
        vm.KindFilter = BrowserViewModel.KindFilters[0];
        vm.FavoritesOnly = true;
        Assert.True(vm.IsFiltered);
        Assert.Same(EmptyListHints.AssetsFilteredOut, vm.EmptyHint);
        vm.FavoritesOnly = false;
        Assert.False(vm.IsFiltered);
    }

    [Fact]
    public async Task EmptyHint_NoAssets_ButtonAddsFolder()
    {
        var services = new BrowserServices
        {
            Router = new AssetLoadRouter(_fakes.Navigator),
            Library = _library,
            Builder = new AudioCatalogBuilder(_reader),
            Previewer = new AssetPreviewer(_fakes.AudioOutput, _fakes.Instruments, _opener),
            BuiltInFolders = Array.Empty<AssetFolder>(),
            Dialogs = _fakes.Dialogs,
            Status = _fakes.Status,
            Logger = _fakes.Logger,
            RunInBackground = work => Task.FromResult(work()),
        };
        var vm = new BrowserViewModel(services);
        await vm.ActivateAsync();
        Assert.Empty(vm.Items);
        Assert.Same(EmptyListHints.AssetsNone, vm.EmptyHint);

        // 素材がないときは、絞り込み中でも「フォルダを追加」
        vm.SearchText = "x";
        Assert.Same(EmptyListHints.AssetsNone, vm.EmptyHint);
        vm.SearchText = "";

        // ボタンでフォルダを選ぶ → 追加して探し直し、素材が出れば案内は消える
        _fakes.Dialogs.FolderResult = Path.Combine(_dir.Path, "rec");
        vm.EmptyHintCommand.Execute(null);
        Assert.Contains(Path.Combine(_dir.Path, "rec"), vm.Folders);
        Assert.Equal(2, vm.Items.Count);
        Assert.Null(vm.EmptyHint);
    }

    [Fact]
    public async Task Selection_UpdatesDetailsAndActions()
    {
        BrowserViewModel vm = await CreateScanned();
        Assert.Equal("", vm.LoadHint);
        Assert.Null(vm.SelectedKindOverride);
        Assert.False(vm.CanChangeKind);
        Assert.False(vm.CanPreviewSelected);
        Assert.False(vm.ToggleFavoriteCommand.CanExecute(null));

        vm.SelectedItem = Find(vm, "ベース");
        Assert.Equal(new[] { "シンセで使う" }, vm.LoadActions.Select(a => a.Label).ToArray());
        Assert.Equal("", vm.LoadHint);

        // 選んだまま作り直しても、選んだまま
        await vm.RescanAsync();
        Assert.Equal("ベース", vm.SelectedItem!.Name);
        vm.EditTagsText = null!;
        Assert.Equal("", vm.EditTagsText);
        Assert.Null(vm.SelectedKindOverride);
        Assert.True(vm.CanPreviewSelected);

        vm.SelectedItem = Find(vm, "kick");
        Assert.Equal(new[] { "サンプラーへ" }, vm.LoadActions.Select(a => a.Label).ToArray());
        Assert.Equal("自動判定", vm.SelectedKindOverride!.Label);
        Assert.True(vm.CanChangeKind);
        Assert.Equal("", vm.EditTagsText);
    }

    [Fact]
    public async Task KindOverride_ChangesKindAndIgnoresInvalid()
    {
        BrowserViewModel vm = await CreateScanned();
        vm.SelectedKindOverride = BrowserViewModel.KindOverrides[1];   // 何も選んでいない → 無視

        vm.SelectedItem = Find(vm, "kick");
        vm.SelectedKindOverride = BrowserViewModel.KindOverrides.Single(c => c.Kind == AssetKind.Loop);
        Assert.Equal(AssetKind.Loop, vm.SelectedItem!.Kind);
        Assert.Equal(AssetKind.Loop, vm.SelectedKindOverride!.Kind);
        vm.SelectedKindOverride = null;                                 // null → 無視
        Assert.Equal(AssetKind.Loop, vm.SelectedItem.Kind);

        vm.SelectedKindOverride = BrowserViewModel.KindOverrides[0];   // 自動判定へ戻す
        Assert.Equal(AssetKind.OneShot, vm.SelectedItem.Kind);

        // 音声に音声以外の種類が保存されていたら「自動判定」と表示する
        _library.SetKindOverride(vm.SelectedItem.Item.Key, AssetKind.SynthPreset);
        Assert.Equal("自動判定", vm.SelectedKindOverride!.Label);

        vm.SelectedItem = Find(vm, "ベース");
        vm.SelectedKindOverride = BrowserViewModel.KindOverrides[1];   // 音声以外 → 無視
        Assert.Equal(AssetKind.SynthPreset, vm.SelectedItem!.Kind);
        Assert.Equal("自動判定", BrowserViewModel.KindOverrides[0].ToString());
    }

    [Fact]
    public async Task Load_SuccessSwitchesMode_FailureStays()
    {
        BrowserViewModel vm = await CreateScanned();
        vm.SelectedItem = Find(vm, "ベース");
        vm.PreviewCommand.Execute(null);
        vm.LoadActions[0].Command.Execute(null);

        Assert.Equal("ベース", Assert.Single(_synth.Loaded).Name);
        Assert.Equal(new[] { "synth" }, _fakes.Navigator.Switched);
        Assert.Contains("「ベース」を読み込みました（シンセで使う）", _fakes.Status.Messages);
        Assert.Empty(_fakes.AudioOutput.Sources);  // 読み込む前に試聴は止める

        _synth.Result = false;
        vm.LoadActions[0].Command.Execute(null);
        Assert.Single(_fakes.Navigator.Switched);
    }

    [Fact]
    public async Task Load_NoTarget_ShowsHint()
    {
        BrowserViewModel vm = await CreateScanned();
        _router.Register(new FakeTarget("x", _ => null));
        var lonely = new FakeTarget("recorder", _ => null);
        lonely.Assets.Add(new AssetReference(AssetKind.EffectPreset, "リバーブ", null));
        _router.RegisterProvider(lonely);
        await vm.RescanAsync();

        vm.SelectedItem = Find(vm, "リバーブ");
        Assert.Empty(vm.LoadActions);
        Assert.Equal("この素材を読み込めるモードはありません", vm.LoadHint);
        Assert.False(vm.CanPreviewSelected);
    }

    [Fact]
    public async Task Preview_NoOutputDevice_ShowsMessageAndPlaysNothing()
    {
        BrowserViewModel vm = await CreateScanned();
        _fakes.AudioOutput.IsDeviceOpen = false;

        vm.SelectedItem = Find(vm, "kick");
        vm.PreviewCommand.Execute(null);
        vm.SelectedItem = Find(vm, "ベース");
        vm.PreviewCommand.Execute(null);

        Assert.Empty(_opener.Owners);
        Assert.Empty(_fakes.Instruments.Created);
        Assert.Empty(_fakes.AudioOutput.Sources);
        Assert.Equal(2, _fakes.Dialogs.Errors.Count);
        Assert.All(_fakes.Dialogs.Errors, m => Assert.Equal(MusicSoftware.Audio.Modes.OutputDeviceCheck.Message, m));
    }

    [Fact]
    public async Task Preview_AudioSynthKitAndError()
    {
        BrowserViewModel vm = await CreateScanned();

        vm.SelectedItem = Find(vm, "kick");
        vm.PreviewCommand.Execute(null);
        Assert.Single(_opener.Owners);

        vm.SelectedItem = Find(vm, "ベース");
        vm.PreviewCommand.Execute(null);
        vm.SelectedItem = Find(vm, "キット1");
        vm.PreviewCommand.Execute(null);
        Assert.Equal(new[] { "ベース", "サンプラー: キット1 (パッド)" }, _fakes.Instruments.Created.Select(s => s.PresetName).ToArray());
        Assert.True(_fakes.Instruments.Created[0].Disposed);

        vm.StopPreviewCommand.Execute(null);
        Assert.Empty(_fakes.AudioOutput.Sources);

        _opener.Error = new InvalidDataException("broken data");
        vm.SelectedItem = Find(vm, "kick");
        vm.PreviewCommand.Execute(null);
        Assert.Contains("「kick」を試聴できませんでした（このファイルの形式に対応していないか、ファイルが壊れています）", _fakes.Status.Messages);

        vm.Deactivate();
    }

    [Fact]
    public async Task Folders_AddDuplicateInvalidCancelRemove()
    {
        BrowserViewModel vm = await CreateScanned();
        string extra = Path.Combine(_dir.Path, "extra");
        _dir.File("extra/pad.wav");

        _fakes.Dialogs.FolderResult = null;           // 取り消し
        vm.AddFolderCommand.Execute(null);
        Assert.Empty(vm.Folders);

        _fakes.Dialogs.FolderResult = extra;
        vm.AddFolderCommand.Execute(null);
        Assert.Equal(new[] { extra }, vm.Folders);
        Assert.Equal("extra", vm.AllFolders()[^1].Name);
        Assert.Contains(vm.Items, i => i.Name == "pad" && i.SourceName == "extra");

        vm.AddFolderCommand.Execute(null);
        Assert.Contains("そのフォルダはすでに追加されています", _fakes.Status.Messages);

        _fakes.Dialogs.FolderResult = "  ";
        vm.AddFolderCommand.Execute(null);
        Assert.Contains("そのフォルダは使えません", _fakes.Status.Messages);

        Assert.False(vm.RemoveFolderCommand.CanExecute(null));
        vm.SelectedFolder = extra;
        Assert.True(vm.RemoveFolderCommand.CanExecute(null));
        vm.RemoveFolderCommand.Execute(null);
        Assert.Empty(vm.Folders);
        Assert.Null(vm.SelectedFolder);
        Assert.DoesNotContain(vm.Items, i => i.Name == "pad");

        // 外側で消されていたら何もしない
        _library.AddFolder("/gone");
        vm.SelectedFolder = "/other";
        vm.RemoveFolderCommand.Execute(null);
    }

    [Fact]
    public void AllFolders_RootPathKeepsWholePathAsName()
    {
        _library.AddFolder("/");
        var vm = new BrowserViewModel(Services());
        Assert.Equal("/", vm.AllFolders()[^1].Name);
    }

    [Fact]
    public async Task SaveFailure_IsReported()
    {
        var library = new AssetLibrary(new AssetLibraryData(), new AssetLibraryStore(_dir.File("blocker")));
        BrowserServices services = Services();
        var vm = new BrowserViewModel(new BrowserServices
        {
            Router = services.Router,
            Library = library,
            Builder = services.Builder,
            Previewer = services.Previewer,
            BuiltInFolders = services.BuiltInFolders,
            Dialogs = services.Dialogs,
            Status = services.Status,
            Logger = services.Logger,
            RunInBackground = services.RunInBackground,
        });
        await vm.RescanAsync();
        vm.SelectedItem = vm.Items[0];
        vm.ToggleFavoriteCommand.Execute(null);
        Assert.Contains("素材ブラウザのデータを保存できませんでした（ログを確認してください）", _fakes.Status.Messages);
    }

    [Fact]
    public async Task SettingSameValues_DoesNothing()
    {
        BrowserViewModel vm = await CreateScanned();
        int changes = 0;
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => { changes++; names.Add(e.PropertyName); };
        vm.SearchText = vm.SearchText;
        vm.KindFilter = vm.KindFilter;
        vm.FavoritesOnly = vm.FavoritesOnly;
        vm.SelectedItem = vm.SelectedItem;
        vm.SelectedFolder = vm.SelectedFolder;
        vm.EditTagsText = vm.EditTagsText;
        Assert.Equal("", string.Join(",", names));

        int tagChanges = 0;
        var tag = new TagFilterViewModel("x", false, () => tagChanges++);
        tag.IsChecked = false;
        Assert.Equal(0, tagChanges);
        tag.IsChecked = true;
        Assert.Equal(1, tagChanges);
    }

    [Fact]
    public void Settings_RoundTrip()
    {
        var vm = new BrowserViewModel(Services(), new BrowserSettings { SearchText = "kick", KindFilter = "OneShot", FavoritesOnly = true });
        Assert.Equal("kick", vm.SearchText);
        Assert.Equal(AssetKind.OneShot, vm.KindFilter.Kind);
        Assert.True(vm.FavoritesOnly);

        BrowserSettings saved = vm.CreateSettings();
        Assert.Equal("kick", saved.SearchText);
        Assert.Equal("OneShot", saved.KindFilter);
        Assert.True(saved.FavoritesOnly);

        BrowserSettings empty = new BrowserViewModel(Services(), new BrowserSettings { KindFilter = "不明" }).CreateSettings();
        Assert.Null(empty.SearchText);
        Assert.Null(empty.KindFilter);
        Assert.False(empty.FavoritesOnly);
        Assert.Throws<ArgumentNullException>(() => new BrowserViewModel(null!));
    }

    [Fact]
    public async Task Defaults_UseTaskRun()
    {
        var services = new BrowserServices
        {
            Router = _router,
            Library = _library,
            Builder = new AudioCatalogBuilder(_reader),
            Previewer = new AssetPreviewer(_fakes.AudioOutput, _fakes.Instruments, _opener),
            BuiltInFolders = Array.Empty<AssetFolder>(),
            Dialogs = _fakes.Dialogs,
            Status = _fakes.Status,
            Logger = _fakes.Logger,
        };
        AudioCatalog result = await services.RunInBackground(() => new AudioCatalog(Array.Empty<AssetItem>(), Array.Empty<DurationUpdate>(), Array.Empty<string>()));
        Assert.Empty(result.Items);
    }
}

/// <summary>素材の項目をほかのモードへドラッグで運ぶファイル（Issue #114）。</summary>
public class AssetItemDragTests
{
    [Theory]
    [InlineData(AssetKind.Loop, "/l.wav", "/l.wav")]           // 音声 → ファイルを運ぶ
    [InlineData(AssetKind.LongAudio, "/s.mp3", "/s.mp3")]
    [InlineData(AssetKind.SynthPreset, null, null)]            // プリセット → 運ばない
    [InlineData(AssetKind.SamplerKit, null, null)]
    public void 音声だけファイルを運ぶ(AssetKind kind, string? path, string? expected)
    {
        var library = new AssetLibrary(new AssetLibraryData());
        var vm = new AssetItemViewModel(new AssetItem("k", kind, "n", "s", path), library);
        Assert.Equal(expected, vm.DragFilePath);
    }
}
