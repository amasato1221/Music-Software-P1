namespace MusicSoftware.Core.Files;

/// <summary>最近使ったファイル1件（ファイルのフルパスと、開くモードのID）。</summary>
public sealed record RecentFile(string Path, string ModeId)
{
    /// <summary>メニューに出すファイル名</summary>
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>設定ファイルに保存する形（読めない値が入っていても落ちないよう、すべて null を許す）。</summary>
public sealed class RecentFileEntry
{
    /// <summary>ファイルのフルパス</summary>
    public string? Path { get; set; }

    /// <summary>開くモードのID</summary>
    public string? ModeId { get; set; }
}

/// <summary>
/// 「最近使ったファイル」の一覧（モードをまたいで新しい順に <see cref="MaxCount"/> 件まで）。
/// 同じファイル（大文字・小文字は区別しない）は1件にまとめ、使うたびに先頭へ移す。
/// </summary>
public sealed class RecentFileList
{
    /// <summary>覚えておく件数</summary>
    public const int MaxCount = 10;

    private readonly List<RecentFile> _items = new();

    /// <summary>一覧（新しい順）</summary>
    public IReadOnlyList<RecentFile> Items => _items;

    /// <summary>
    /// 保存した値から作る。パスかモードIDが空のもの・重複は飛ばし、<see cref="MaxCount"/> 件を超えた分は捨てる。
    /// </summary>
    public static RecentFileList Load(IEnumerable<RecentFileEntry?>? saved)
    {
        var list = new RecentFileList();
        foreach (RecentFileEntry? entry in saved ?? Enumerable.Empty<RecentFileEntry?>())
        {
            if (list._items.Count >= MaxCount)
            {
                break;
            }

            if (entry is null || string.IsNullOrWhiteSpace(entry.Path) || string.IsNullOrWhiteSpace(entry.ModeId) || list.IndexOf(entry.Path) >= 0)
            {
                continue;
            }

            list._items.Add(new RecentFile(entry.Path, entry.ModeId));
        }

        return list;
    }

    /// <summary>使ったファイルを先頭に入れる（あれば先頭へ移し、モードIDは新しいものにする）。空のパス・モードIDは無視して false。</summary>
    public bool Add(string? path, string? modeId)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(modeId))
        {
            return false;
        }

        int index = IndexOf(path);
        if (index >= 0)
        {
            _items.RemoveAt(index);
        }

        _items.Insert(0, new RecentFile(path, modeId));
        if (_items.Count > MaxCount)
        {
            _items.RemoveAt(MaxCount);
        }

        return true;
    }

    /// <summary>一覧から外す。なければ false。</summary>
    public bool Remove(string path)
    {
        int index = IndexOf(path);
        if (index < 0)
        {
            return false;
        }

        _items.RemoveAt(index);
        return true;
    }

    /// <summary>一覧を空にする。</summary>
    public void Clear() => _items.Clear();

    /// <summary>設定ファイルに保存する形にする。</summary>
    public List<RecentFileEntry> Export() => _items.Select(f => new RecentFileEntry { Path = f.Path, ModeId = f.ModeId }).ToList();

    /// <summary>
    /// メニューの見出し（先頭9件は「_1 」～「_9 」でキー操作で選べる。10件目は「10 」）。
    /// ファイル名の「_」はアクセスキーにならないよう「__」にする。
    /// </summary>
    public static string MenuHeader(int index, RecentFile file, string modeName)
    {
        ArgumentNullException.ThrowIfNull(file);
        int number = index + 1;
        string prefix = number <= 9 ? $"_{number} " : $"{number} ";
        return $"{prefix}{file.FileName.Replace("_", "__", StringComparison.Ordinal)}（{modeName}）";
    }

    private int IndexOf(string path) => _items.FindIndex(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
}
