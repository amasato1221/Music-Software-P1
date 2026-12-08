using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Library;

/// <summary>フォルダを追加した結果。</summary>
public enum FolderAddResult
{
    /// <summary>追加した</summary>
    Added,

    /// <summary>空の文字列など、場所として使えない</summary>
    Invalid,

    /// <summary>すでに一覧にある</summary>
    Duplicate,
}

/// <summary>
/// タグ・お気に入り・種類の手直し・追加フォルダ・長さの控えを持つ。変更のたびに保存する。UI スレッドだけで使う。
/// </summary>
public sealed class AssetLibrary
{
    private readonly AssetLibraryStore? _store;
    private readonly AssetLibraryData _data;

    /// <summary>作成する（保存先から読み込む）。</summary>
    public AssetLibrary(AssetLibraryStore store)
        : this(store.Load(), store)
    {
    }

    /// <summary>データを指定して作成する（保存先が null なら保存しない）。</summary>
    public AssetLibrary(AssetLibraryData data, AssetLibraryStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        _data = data;
        _store = store;
        if (_data.Items.Comparer != StringComparer.OrdinalIgnoreCase)
        {
            _data.Items = new Dictionary<string, AssetMetadata>(_data.Items, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>直前の保存に失敗したか</summary>
    public bool LastSaveFailed { get; private set; }

    /// <summary>利用者が追加したフォルダ</summary>
    public IReadOnlyList<string> Folders => _data.Folders;

    /// <summary>素材の情報（なければ null）。</summary>
    public AssetMetadata? Find(string key) => _data.Items.TryGetValue(key, out AssetMetadata? meta) ? meta : null;

    /// <summary>利用者が付けたタグ（なければ空）。</summary>
    public IReadOnlyList<string> GetTags(string key) => Find(key)?.Tags ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>お気に入りか。</summary>
    public bool IsFavorite(string key) => Find(key)?.Favorite ?? false;

    /// <summary>利用者が決めた種類（なければ null）。</summary>
    public AssetKind? GetKindOverride(string key) => Find(key)?.KindOverride;

    /// <summary>使われているタグの一覧（大文字・小文字を区別せずまとめ、名前順）。</summary>
    public IReadOnlyList<string> AllTags()
    {
        var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AssetMetadata meta in _data.Items.Values)
        {
            set.UnionWith(meta.Tags);
        }

        return set.ToList();
    }

    /// <summary>タグを置き換える。</summary>
    public void SetTags(string key, IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        Update(key, meta => meta.Tags = tags.ToList());
    }

    /// <summary>お気に入りを切り替える。</summary>
    public void SetFavorite(string key, bool favorite) => Update(key, meta => meta.Favorite = favorite);

    /// <summary>種類を手で決める（null で自動判定に戻す）。</summary>
    public void SetKindOverride(string key, AssetKind? kind) => Update(key, meta => meta.KindOverride = kind);

    /// <summary>長さの控えを返す。ファイルの大きさと更新日時が控えたときと同じときだけ使う。</summary>
    public bool TryGetCachedDuration(string key, long size, long modifiedTicks, out TimeSpan? duration)
    {
        AssetMetadata? meta = Find(key);
        if (meta is not null && meta.FileSize == size && meta.ModifiedTicks == modifiedTicks && meta.DurationSeconds is double seconds)
        {
            duration = TimeSpan.FromSeconds(seconds);
            return true;
        }

        duration = null;
        return false;
    }

    /// <summary>長さを控える（まとめて保存するため、ここでは保存しない）。長さがわからなければ控えない。</summary>
    public void CacheDuration(string key, long size, long modifiedTicks, TimeSpan? duration)
    {
        if (duration is not TimeSpan length)
        {
            return;
        }

        AssetMetadata meta = GetOrCreate(key);
        meta.DurationSeconds = length.TotalSeconds;
        meta.FileSize = size;
        meta.ModifiedTicks = modifiedTicks;
    }

    /// <summary>長さの控えの写しを作る（別スレッドで一覧を作るときに渡す）。</summary>
    public IReadOnlyDictionary<string, Catalog.CachedDuration> SnapshotDurations()
    {
        var result = new Dictionary<string, Catalog.CachedDuration>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, AssetMetadata meta) in _data.Items)
        {
            if (meta.DurationSeconds is double seconds && meta.FileSize is long size && meta.ModifiedTicks is long ticks)
            {
                result[key] = new Catalog.CachedDuration(size, ticks, TimeSpan.FromSeconds(seconds));
            }
        }

        return result;
    }

    /// <summary>新しく調べた長さを控えに入れ、1回だけ保存する。1件もなければ保存しない。</summary>
    public void ApplyDurations(IReadOnlyCollection<Catalog.DurationUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(updates);
        if (updates.Count == 0)
        {
            return;
        }

        foreach (Catalog.DurationUpdate update in updates)
        {
            CacheDuration(update.Key, update.Size, update.ModifiedTicks, update.Duration);
        }

        Save();
    }

    /// <summary>フォルダを追加する。</summary>
    public FolderAddResult AddFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return FolderAddResult.Invalid;
        }

        string trimmed = path.Trim();
        if (_data.Folders.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
        {
            return FolderAddResult.Duplicate;
        }

        _data.Folders.Add(trimmed);
        Save();
        return FolderAddResult.Added;
    }

    /// <summary>フォルダを一覧から外す（ファイルは消さない）。外したら true。</summary>
    public bool RemoveFolder(string path)
    {
        int index = _data.Folders.FindIndex(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }

        _data.Folders.RemoveAt(index);
        Save();
        return true;
    }

    /// <summary>保存する。保存先がなければ何もしない。</summary>
    public void Save()
    {
        if (_store is null)
        {
            return;
        }

        LastSaveFailed = !_store.Save(_data);
    }

    private void Update(string key, Action<AssetMetadata> change)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        AssetMetadata meta = GetOrCreate(key);
        change(meta);
        if (meta.IsEmpty)
        {
            _data.Items.Remove(key);
        }

        Save();
    }

    private AssetMetadata GetOrCreate(string key)
    {
        if (!_data.Items.TryGetValue(key, out AssetMetadata? meta))
        {
            meta = new AssetMetadata();
            _data.Items[key] = meta;
        }

        return meta;
    }
}
