using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Catalog;

/// <summary>長さの控え1つ分（別スレッドへ渡す写し）。</summary>
/// <param name="Size">ファイルの大きさ</param>
/// <param name="ModifiedTicks">更新日時</param>
/// <param name="Duration">長さ</param>
public sealed record CachedDuration(long Size, long ModifiedTicks, TimeSpan Duration);

/// <summary>新しく調べた長さ（UI スレッドで控えに入れる）。</summary>
/// <param name="Key">素材のキー</param>
/// <param name="Size">ファイルの大きさ</param>
/// <param name="ModifiedTicks">更新日時</param>
/// <param name="Duration">長さ（読めなければ null）</param>
public sealed record DurationUpdate(string Key, long Size, long ModifiedTicks, TimeSpan? Duration);

/// <summary>音声フォルダを調べた結果。</summary>
/// <param name="Items">素材</param>
/// <param name="NewDurations">新しく調べた長さ</param>
/// <param name="TruncatedFolders">上限に達して途中でやめたフォルダの名前</param>
public sealed record AudioCatalog(IReadOnlyList<AssetItem> Items, IReadOnlyList<DurationUpdate> NewDurations, IReadOnlyList<string> TruncatedFolders);

/// <summary>
/// 音声フォルダの中身から素材の一覧を作る。時間がかかるため別スレッドで動かす（保存データには触らない）。
/// </summary>
public sealed class AudioCatalogBuilder
{
    private readonly IAudioInfoReader _reader;
    private readonly int _maxFilesPerFolder;
    private readonly Func<string, int, CancellationToken, AudioFileScanResult> _scan;

    /// <summary>作成する。</summary>
    /// <param name="reader">長さを調べる</param>
    /// <param name="maxFilesPerFolder">1つのフォルダで探すファイル数の上限</param>
    /// <param name="scan">フォルダを調べる処理（確認用に差し替える。null なら <see cref="AudioFileScanner.Scan"/>）</param>
    public AudioCatalogBuilder(IAudioInfoReader reader, int maxFilesPerFolder = AudioFileScanner.MaxFiles,
        Func<string, int, CancellationToken, AudioFileScanResult>? scan = null)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _maxFilesPerFolder = maxFilesPerFolder;
        _scan = scan ?? AudioFileScanner.Scan;
    }

    /// <summary>作る。同じファイルが複数のフォルダに当たったら最初のフォルダの分だけ残す。</summary>
    /// <param name="folders">調べるフォルダ（並び順に調べる）</param>
    /// <param name="cache">長さの控えの写し（キー → 控え）</param>
    /// <param name="cancellationToken">中止</param>
    public AudioCatalog Build(IEnumerable<AssetFolder> folders, IReadOnlyDictionary<string, CachedDuration> cache, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(cache);
        var items = new List<AssetItem>();
        var updates = new List<DurationUpdate>();
        var truncated = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (AssetFolder folder in folders)
        {
            AudioFileScanResult scan;
            try
            {
                scan = _scan(folder.Path, _maxFilesPerFolder, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // 外付けドライブが外れたなどで読めないフォルダは飛ばす
                continue;
            }

            if (scan.Truncated)
            {
                truncated.Add(folder.Name);
            }

            foreach (AudioFileEntry file in scan.Files)
            {
                string key = AssetItem.FileKey(file.FullPath);
                if (!seen.Add(key))
                {
                    continue;
                }

                TimeSpan? duration = LookupDuration(key, file, cache, updates);
                string name = Path.GetFileNameWithoutExtension(file.FullPath);
                AssetKind kind = AudioClassifier.Classify(name, duration, folder.FixedKind);
                IReadOnlyList<string> autoTags = folder.AutoTag is null ? Array.Empty<string>() : new[] { folder.AutoTag };
                items.Add(new AssetItem(key, kind, name, folder.Name, file.FullPath, duration, AudioClassifier.ParseBpm(name), autoTags));
            }
        }

        return new AudioCatalog(items, updates, truncated);
    }

    private TimeSpan? LookupDuration(string key, AudioFileEntry file, IReadOnlyDictionary<string, CachedDuration> cache, List<DurationUpdate> updates)
    {
        if (cache.TryGetValue(key, out CachedDuration? cached) && cached.Size == file.Size && cached.ModifiedTicks == file.ModifiedTicks)
        {
            return cached.Duration;
        }

        TimeSpan? duration = _reader.GetDuration(file.FullPath);
        updates.Add(new DurationUpdate(key, file.Size, file.ModifiedTicks, duration));
        return duration;
    }
}
