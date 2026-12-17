using System.Collections.ObjectModel;
using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Library;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Browser.Preview;
using MusicSoftware.Browser.Search;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Browser.ViewModels;

/// <summary>
/// 素材ブラウザの画面。素材を1か所に集めて検索・タグ付け・試聴し、各モードへ読み込む。
/// </summary>
public sealed class BrowserViewModel : ObservableObject
{
    /// <summary>種類の絞り込みの選択肢（先頭は「すべて」）</summary>
    public static IReadOnlyList<KindChoice> KindFilters { get; } = new[] { new KindChoice("すべて", null) }
        .Concat(Enum.GetValues<AssetKind>().Select(k => new KindChoice(AssetKinds.DisplayName(k), k)))
        .ToArray();

    /// <summary>音声の種類の手直しの選択肢（先頭は「自動判定」）</summary>
    public static IReadOnlyList<KindChoice> KindOverrides { get; } = new[]
    {
        new KindChoice("自動判定", null),
        new KindChoice(AssetKinds.DisplayName(AssetKind.Loop), AssetKind.Loop),
        new KindChoice(AssetKinds.DisplayName(AssetKind.OneShot), AssetKind.OneShot),
        new KindChoice(AssetKinds.DisplayName(AssetKind.LongAudio), AssetKind.LongAudio),
    };

    private readonly BrowserServices _services;
    private readonly List<AssetItemViewModel> _all = new();
    private string _searchText;
    private KindChoice _kindFilter;
    private bool _favoritesOnly;
    private AssetItemViewModel? _selectedItem;
    private string _editTagsText = "";
    private string? _selectedFolder;
    private bool _isScanning;
    private bool _scannedOnce;
    private string _countText = "";

    /// <summary>作成する。</summary>
    public BrowserViewModel(BrowserServices services, BrowserSettings? settings = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        settings ??= new BrowserSettings();
        _searchText = settings.SearchText ?? "";
        _kindFilter = KindFilters.FirstOrDefault(c => c.Kind?.ToString() == settings.KindFilter) ?? KindFilters[0];
        _favoritesOnly = settings.FavoritesOnly;

        Folders = new ObservableCollection<string>(services.Library.Folders);
        BuiltInFolderTexts = services.BuiltInFolders.Select(f => $"{f.Name}：{f.Path}").ToArray();

        RescanCommand = new RelayCommand(() => _ = RescanAsync(), () => !_isScanning);
        AddFolderCommand = new RelayCommand(AddFolder, () => !_isScanning);
        RemoveFolderCommand = new RelayCommand(RemoveFolder, () => _selectedFolder is not null && !_isScanning);
        PreviewCommand = new RelayCommand(Preview, () => CanPreviewSelected);
        StopPreviewCommand = new RelayCommand(StopPreview);
        ToggleFavoriteCommand = new RelayCommand(ToggleFavorite, () => _selectedItem is not null);
        ApplyTagsCommand = new RelayCommand(ApplyTags, () => _selectedItem is not null);
        ClearFiltersCommand = new RelayCommand(ClearFilters);
        EmptyHintCommand = new RelayCommand(RunEmptyHintAction);
    }

    // ───────────── 一覧と絞り込み ─────────────

    /// <summary>絞り込んだ素材</summary>
    public ObservableCollection<AssetItemViewModel> Items { get; } = new();

    /// <summary>タグの絞り込み（使われているタグ）</summary>
    public ObservableCollection<TagFilterViewModel> TagFilters { get; } = new();

    /// <summary>検索語</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? ""))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>種類の絞り込み</summary>
    public KindChoice KindFilter
    {
        get => _kindFilter;
        set
        {
            if (value is not null && SetProperty(ref _kindFilter, value))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>お気に入りだけ表示</summary>
    public bool FavoritesOnly
    {
        get => _favoritesOnly;
        set
        {
            if (SetProperty(ref _favoritesOnly, value))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>件数の表示（「表示数 / 全体 件」）</summary>
    public string CountText
    {
        get => _countText;
        private set => SetProperty(ref _countText, value);
    }

    /// <summary>
    /// 一覧が空のときの案内（Issue #190。一覧に 1 件以上あれば null）。
    /// 探している最中（まだ一度も探していないときを含む）・素材が 0 件（フォルダを追加）・絞り込みで 0 件（絞り込みを外す）を <see cref="EmptyListHints.ForAssets"/> で決める。
    /// </summary>
    public EmptyListHint? EmptyHint => EmptyListHints.ForAssets(_all.Count, Items.Count, IsFiltered, _isScanning || !_scannedOnce);

    /// <summary>案内のボタン（素材が 0 件ならフォルダを追加、そうでなければ絞り込みを外す）</summary>
    public RelayCommand EmptyHintCommand { get; }

    /// <summary>絞り込みの条件があるか（検索語・種類・タグ・お気に入りのどれか）</summary>
    public bool IsFiltered => EmptyListHints.IsAssetFilterActive(_searchText, _kindFilter.Kind is not null, TagFilters.Count(t => t.IsChecked), _favoritesOnly);

    /// <summary>一覧を作っている最中か</summary>
    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            // 呼ぶ側が必ず true と false を交互に設定する
            _isScanning = value;
            OnPropertyChanged();
            RescanCommand.RaiseCanExecuteChanged();
            AddFolderCommand.RaiseCanExecuteChanged();
            RemoveFolderCommand.RaiseCanExecuteChanged();
            OnPropertyChanged(nameof(EmptyHint));
        }
    }

    /// <summary>今の絞り込み条件</summary>
    public AssetQuery CurrentQuery => new(
        _searchText,
        _kindFilter.Kind,
        TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToArray(),
        _favoritesOnly);

    /// <summary>一覧を作り直す</summary>
    public RelayCommand RescanCommand { get; }

    /// <summary>絞り込みをすべて外す</summary>
    public RelayCommand ClearFiltersCommand { get; }

    // ───────────── 選んでいる素材 ─────────────

    /// <summary>選んでいる素材</summary>
    public AssetItemViewModel? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (SetProperty(ref _selectedItem, value))
            {
                OnSelectionChanged();
            }
        }
    }

    /// <summary>タグの入力欄（「,」「、」や空白で区切る）</summary>
    public string EditTagsText
    {
        get => _editTagsText;
        set => SetProperty(ref _editTagsText, value ?? "");
    }

    /// <summary>種類の手直し（音声のときだけ使える）</summary>
    public KindChoice? SelectedKindOverride
    {
        get
        {
            if (_selectedItem is null || !_selectedItem.IsAudio)
            {
                return null;
            }

            AssetKind? current = _services.Library.GetKindOverride(_selectedItem.Item.Key);
            return KindOverrides.FirstOrDefault(c => c.Kind == current) ?? KindOverrides[0];
        }

        set
        {
            if (value is null || _selectedItem is null || !_selectedItem.IsAudio)
            {
                return;
            }

            _services.Library.SetKindOverride(_selectedItem.Item.Key, value.Kind);
            ReportIfSaveFailed();
            _selectedItem.Refresh(_services.Library);
            OnPropertyChanged();
            RebuildLoadActions();
            ApplyFilter();
        }
    }

    /// <summary>種類を手直しできるか（音声を選んでいるとき）</summary>
    public bool CanChangeKind => _selectedItem?.IsAudio == true;

    /// <summary>選んでいる素材を試聴できるか</summary>
    public bool CanPreviewSelected => _selectedItem is not null
        && AssetPreviewer.CanPreview(_selectedItem.Kind, _selectedItem.Item.FilePath, _selectedItem.Item.PreviewPreset);

    /// <summary>選んでいる素材の読み込み先（ボタン）</summary>
    public ObservableCollection<LoadActionViewModel> LoadActions { get; } = new();

    /// <summary>読み込み先がないときの案内（あれば空）</summary>
    public string LoadHint => _selectedItem is not null && LoadActions.Count == 0 ? "この素材を読み込めるモードはありません" : "";

    /// <summary>試聴する</summary>
    public RelayCommand PreviewCommand { get; }

    /// <summary>試聴を止める</summary>
    public RelayCommand StopPreviewCommand { get; }

    /// <summary>お気に入りを切り替える</summary>
    public RelayCommand ToggleFavoriteCommand { get; }

    /// <summary>タグの入力欄の内容で置き換える</summary>
    public RelayCommand ApplyTagsCommand { get; }

    // ───────────── フォルダ ─────────────

    /// <summary>利用者が追加したフォルダ</summary>
    public ObservableCollection<string> Folders { get; }

    /// <summary>アプリが決めたフォルダ（表示用）</summary>
    public IReadOnlyList<string> BuiltInFolderTexts { get; }

    /// <summary>選んでいる追加フォルダ</summary>
    public string? SelectedFolder
    {
        get => _selectedFolder;
        set
        {
            if (SetProperty(ref _selectedFolder, value))
            {
                RemoveFolderCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>フォルダを追加する</summary>
    public RelayCommand AddFolderCommand { get; }

    /// <summary>選んでいるフォルダを一覧から外す（ファイルは消さない）</summary>
    public RelayCommand RemoveFolderCommand { get; }

    // ───────────── モードの出入り ─────────────

    /// <summary>タブが表示されたとき。初回だけ一覧を作る。</summary>
    public Task ActivateAsync()
    {
        if (_scannedOnce)
        {
            return Task.CompletedTask;
        }

        return RescanAsync();
    }

    /// <summary>別のタブへ切り替わったとき（試聴を止める）。</summary>
    public void Deactivate() => _services.Previewer.Stop();

    /// <summary>保存する設定。</summary>
    public BrowserSettings CreateSettings() => new()
    {
        SearchText = _searchText.Length == 0 ? null : _searchText,
        KindFilter = _kindFilter.Kind?.ToString(),
        FavoritesOnly = _favoritesOnly,
    };

    /// <summary>
    /// 一覧を作り直す。モードから知らされた素材は UI スレッドで、音声フォルダは別スレッドで集める。
    /// </summary>
    public async Task RescanAsync()
    {
        if (_isScanning)
        {
            return;
        }

        IsScanning = true;
        _scannedOnce = true;
        try
        {
            var items = new List<AssetItem>(CollectProvidedAssets());
            IReadOnlyList<AssetFolder> folders = AllFolders();
            IReadOnlyDictionary<string, CachedDuration> cache = _services.Library.SnapshotDurations();
            AudioCatalog catalog = await _services.RunInBackground(() => _services.Builder.Build(folders, cache));
            _services.Library.ApplyDurations(catalog.NewDurations);
            items.AddRange(catalog.Items);
            ReplaceAll(items);

            string message = $"素材を {items.Count} 件見つけました";
            if (catalog.TruncatedFolders.Count > 0)
            {
                message += $"（{string.Join("、", catalog.TruncatedFolders)} はファイルが多いため {AudioFileScanner.MaxFiles} 件までにしました）";
            }

            _services.Status.Report(message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _services.Logger.Error("素材の一覧を作れませんでした", ex);
            _services.Status.ReportError("素材の一覧を作れませんでした（ログを確認してください）");
        }
        finally
        {
            IsScanning = false;
        }
    }

    /// <summary>調べる音声フォルダ（アプリが決めたフォルダ → 追加フォルダの順）。</summary>
    public IReadOnlyList<AssetFolder> AllFolders()
    {
        var result = new List<AssetFolder>(_services.BuiltInFolders);
        foreach (string folder in _services.Library.Folders)
        {
            string name = Path.GetFileName(folder.TrimEnd('\\', '/'));
            result.Add(new AssetFolder(name.Length == 0 ? folder : name, folder, IsBuiltIn: false));
        }

        return result;
    }

    // ───────────── 内部 ─────────────

    private IEnumerable<AssetItem> CollectProvidedAssets()
    {
        var result = new List<AssetItem>();
        foreach (IAssetProvider provider in _services.Router.Providers)
        {
            try
            {
                foreach (AssetReference reference in provider.ListAssets())
                {
                    result.Add(AssetItem.FromReference(reference, provider.AssetSourceName));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // 1つのモードが失敗しても、ほかの素材は出す
                _services.Logger.Warn($"「{provider.AssetSourceName}」の素材を取得できませんでした", ex);
            }
        }

        return result;
    }

    private void ReplaceAll(IEnumerable<AssetItem> items)
    {
        string? selectedKey = _selectedItem?.Item.Key;
        _all.Clear();
        _all.AddRange(items
            .Select(i => new AssetItemViewModel(i, _services.Library))
            .OrderBy(i => i.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("ja-JP"), true)));
        RebuildTagFilters();
        ApplyFilter(selectedKey);
    }

    private void ApplyFilter() => ApplyFilter(_selectedItem?.Item.Key);

    private void ApplyFilter(string? keepKey)
    {
        AssetQuery query = CurrentQuery;
        Items.Clear();
        foreach (AssetItemViewModel item in _all)
        {
            if (AssetFilter.Matches(item.Facts, query))
            {
                Items.Add(item);
            }
        }

        // 絞り込み後も残っていれば選んだままにする
        SelectedItem = keepKey is null ? null : Items.FirstOrDefault(i => string.Equals(i.Item.Key, keepKey, StringComparison.OrdinalIgnoreCase));
        CountText = $"{Items.Count} / {_all.Count} 件";
        OnPropertyChanged(nameof(EmptyHint));
    }

    private void RebuildTagFilters()
    {
        var checkedTags = new HashSet<string>(TagFilters.Where(t => t.IsChecked).Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AssetItemViewModel item in _all)
        {
            names.UnionWith(item.Tags);
        }

        TagFilters.Clear();
        foreach (string name in names)
        {
            TagFilters.Add(new TagFilterViewModel(name, checkedTags.Contains(name), ApplyFilter));
        }
    }

    private void OnSelectionChanged()
    {
        EditTagsText = _selectedItem is null ? "" : TagText.Format(_services.Library.GetTags(_selectedItem.Item.Key));
        RebuildLoadActions();
        OnPropertyChanged(nameof(SelectedKindOverride));
        OnPropertyChanged(nameof(CanChangeKind));
        OnPropertyChanged(nameof(CanPreviewSelected));
        PreviewCommand.RaiseCanExecuteChanged();
        ToggleFavoriteCommand.RaiseCanExecuteChanged();
        ApplyTagsCommand.RaiseCanExecuteChanged();
    }

    private void RebuildLoadActions()
    {
        LoadActions.Clear();
        if (_selectedItem is not null)
        {
            AssetItemViewModel item = _selectedItem;
            foreach (AssetLoadAction action in _services.Router.GetActions(item.Kind))
            {
                LoadActions.Add(new LoadActionViewModel(action.Label, () => Load(item, action)));
            }
        }

        OnPropertyChanged(nameof(LoadHint));
    }

    private void Load(AssetItemViewModel item, AssetLoadAction action)
    {
        _services.Previewer.Stop();
        if (_services.Router.Load(action, item.ToReference()))
        {
            _services.Status.Report($"「{item.Name}」を読み込みました（{action.Label}）");
        }
    }

    private void Preview()
    {
        // コマンドは試聴できる素材を選んでいるときだけ実行できる
        AssetItemViewModel item = _selectedItem!;

        // 出力先のスピーカーを開いていなければ、メッセージを出して鳴らさない
        if (!OutputDeviceCheck.EnsureReady(_services.Previewer.Output, _services.Dialogs))
        {
            return;
        }

        try
        {
            if (item.IsAudio)
            {
                _services.Previewer.PlayFile(item.Item.FilePath!);
            }
            else
            {
                IReadOnlyList<int> phrase = item.Kind == AssetKind.SamplerKit ? AssetPreviewer.KitPhrase : AssetPreviewer.SynthPhrase;
                _services.Previewer.PlayInstrument(item.Item.PreviewPreset!, phrase);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidDataException
            or ArgumentException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            _services.Logger.Warn($"「{item.Name}」を試聴できませんでした", ex);
            _services.Status.ReportError(FailureExplainer.Short($"「{item.Name}」を試聴できませんでした", ex), FailureExplainer.TechnicalDetail(ex));
        }
    }

    private void StopPreview() => _services.Previewer.Stop();

    private void ToggleFavorite()
    {
        AssetItemViewModel item = _selectedItem!;
        _services.Library.SetFavorite(item.Item.Key, !item.IsFavorite);
        ReportIfSaveFailed();
        item.Refresh(_services.Library);
        ApplyFilter();
    }

    private void ApplyTags()
    {
        AssetItemViewModel item = _selectedItem!;
        IReadOnlyList<string> tags = TagText.Parse(_editTagsText);
        _services.Library.SetTags(item.Item.Key, tags);
        ReportIfSaveFailed();
        item.Refresh(_services.Library);
        EditTagsText = TagText.Format(tags);
        RebuildTagFilters();
        ApplyFilter();
    }

    private void ClearFilters()
    {
        _searchText = "";
        _kindFilter = KindFilters[0];
        _favoritesOnly = false;
        foreach (TagFilterViewModel tag in TagFilters.ToArray())
        {
            // 1つずつ外すと何度も絞り込み直すため、作り直す
            TagFilters[TagFilters.IndexOf(tag)] = new TagFilterViewModel(tag.Name, false, ApplyFilter);
        }

        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(KindFilter));
        OnPropertyChanged(nameof(FavoritesOnly));
        ApplyFilter();
    }

    private void RunEmptyHintAction()
    {
        // 案内のボタンは「フォルダを追加…」か「絞り込みを外す」のどちらか（EmptyListHints.ForAssets と同じ分け方）
        if (_all.Count == 0)
        {
            AddFolder();
        }
        else
        {
            ClearFilters();
        }
    }

    private void AddFolder()
    {
        string? folder = _services.Dialogs.PickFolder("素材を探すフォルダを選んでください（下のフォルダも探します）");
        if (folder is null)
        {
            return;
        }

        switch (_services.Library.AddFolder(folder))
        {
            case FolderAddResult.Added:
                ReportIfSaveFailed();
                Folders.Add(folder.Trim());
                _ = RescanAsync();
                break;
            case FolderAddResult.Duplicate:
                _services.Status.Report("そのフォルダはすでに追加されています");
                break;
            default:
                _services.Status.Report("そのフォルダは使えません");
                break;
        }
    }

    private void RemoveFolder()
    {
        string folder = _selectedFolder!;
        if (_services.Library.RemoveFolder(folder))
        {
            ReportIfSaveFailed();
            Folders.Remove(folder);
            SelectedFolder = null;
            _ = RescanAsync();
        }
    }

    private void ReportIfSaveFailed()
    {
        if (_services.Library.LastSaveFailed)
        {
            _services.Status.ReportError("素材ブラウザのデータを保存できませんでした（ログを確認してください）");
        }
    }
}
