using MusicSoftware.Core.Logging;

namespace MusicSoftware.Core.Recovery;

/// <summary>
/// 自動保存のまとめ役。決まった間隔で各モードの保存していない作業を <see cref="AutoSaveStore"/> へ書き、
/// 正常に終了したらこの起動で書いたコピーを消す。起動時には前回までに残ったコピーの復元・破棄も行う。
/// 呼び出しはすべて UI スレッドから行う（モードの作業をそのまま読み書きするため）。
/// </summary>
public sealed class AutoSaveCoordinator
{
    private readonly AutoSaveStore _store;
    private readonly ProcessIdentity _self;
    private readonly IAppLogger _logger;

    // この起動で書いたコピーの中身（同じ中身なら書き直さない。キーがあれば「書いた」印）
    private readonly Dictionary<string, string> _written = new(StringComparer.Ordinal);
    private DateTime _lastRunUtc;

    /// <summary>作成する。</summary>
    /// <param name="sources">自動保存に対応したモード</param>
    /// <param name="store">復元用コピーの置き場所</param>
    /// <param name="self">このアプリ（プロセス）の印</param>
    /// <param name="nowUtc">今の時刻（最初の自動保存はここから1間隔後）</param>
    /// <param name="logger">ログ（null なら記録しない）</param>
    public AutoSaveCoordinator(IEnumerable<IAutoSaveSource> sources, AutoSaveStore store, ProcessIdentity self, DateTime nowUtc, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        Sources = sources.ToList();
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _self = self ?? throw new ArgumentNullException(nameof(self));
        _logger = logger ?? NullLogger.Instance;
        _lastRunUtc = nowUtc;
    }

    /// <summary>自動保存に対応したモード</summary>
    public IReadOnlyList<IAutoSaveSource> Sources { get; }

    /// <summary>
    /// タイマーから呼ぶ。前回の自動保存から間隔が過ぎていれば自動保存する。
    /// </summary>
    /// <param name="nowUtc">今の時刻</param>
    /// <param name="intervalMinutes">間隔（分）。0 以下なら自動保存しない</param>
    /// <returns>自動保存したら true</returns>
    public bool Tick(DateTime nowUtc, int intervalMinutes)
    {
        if (intervalMinutes <= 0 || nowUtc - _lastRunUtc < TimeSpan.FromMinutes(intervalMinutes))
        {
            return false;
        }

        SaveNow(nowUtc);
        return true;
    }

    /// <summary>今すぐ全モードを自動保存する（保存済みのモードは、この起動で書いたコピーを消す）。</summary>
    public void SaveNow(DateTime nowUtc)
    {
        _lastRunUtc = nowUtc;
        foreach (IAutoSaveSource source in Sources)
        {
            SaveOne(source, nowUtc);
        }
    }

    /// <summary>正常に終了するときに呼ぶ。この起動で書いた復元用コピーをすべて消す。</summary>
    public void CompleteCleanExit()
    {
        foreach (IAutoSaveSource source in Sources)
        {
            try
            {
                _store.Delete(_self, source.AutoSaveId);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Warn($"自動保存のコピーを消せませんでした（{source.AutoSaveName}）", ex);
            }
        }

        _written.Clear();
    }

    /// <summary>
    /// 起動時の確認で選んだとおりに処理する（復元する／捨てる／今は開かない）。
    /// </summary>
    /// <returns>復元の結果（復元以外は空）</returns>
    public RecoveryOutcome Resolve(RecoveryChoice choice, IReadOnlyList<RecoveryItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (choice == RecoveryChoice.Restore)
        {
            return Restore(items);
        }

        if (choice == RecoveryChoice.Discard)
        {
            Discard(items);
        }

        return RecoveryOutcome.Empty;
    }

    /// <summary>
    /// 前回までの作業を復元する。同じモードのコピーが複数あれば一番新しいものを開き、そのモードの古いコピーは捨てる。
    /// 開けなかったコピー（対応するモードがない・中身が壊れているなど）は消さずに残す。
    /// </summary>
    public RecoveryOutcome Restore(IEnumerable<RecoveryItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var restored = new List<string>();
        var failed = new List<string>();
        foreach (IGrouping<string, RecoveryItem> group in items.GroupBy(i => i.SourceId, StringComparer.Ordinal))
        {
            RecoveryItem newest = group.OrderByDescending(i => i.SavedUtc).First();
            IAutoSaveSource? source = Sources.FirstOrDefault(s => s.AutoSaveId == group.Key);
            if (source is null || !TryRestore(source, newest))
            {
                failed.Add(newest.SourceName);
                continue;
            }

            restored.Add(source.AutoSaveId);
            Discard(group);
        }

        return new RecoveryOutcome(restored, failed);
    }

    /// <summary>復元用コピーを捨てる（消せなかったものはログに残して続ける）。</summary>
    public void Discard(IEnumerable<RecoveryItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        foreach (RecoveryItem item in items)
        {
            try
            {
                _store.Discard(item);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Warn($"自動保存のコピーを消せませんでした（{item.SourceName}）", ex);
            }
        }
    }

    private void SaveOne(IAutoSaveSource source, DateTime nowUtc)
    {
        string id = source.AutoSaveId;
        try
        {
            if (source.IsAutoSaveBusy)
            {
                return;
            }

            if (!source.HasUnsavedChanges)
            {
                // 保存した・変更を捨てた：この起動で書いたコピーはもう要らない
                if (_written.Remove(id))
                {
                    _store.Delete(_self, id);
                }

                return;
            }

            AutoSaveSnapshot snapshot = source.CaptureAutoSave();
            if (_written.TryGetValue(id, out string? last) && last == snapshot.Content)
            {
                return;
            }

            _store.Write(_self, id, source.AutoSaveName, snapshot, nowUtc);
            _written[id] = snapshot.Content;
        }
        catch (Exception ex)
        {
            // 自動保存は裏の処理なので、どんな失敗でもアプリを止めない（次の間隔でまた試す）
            _logger.Warn($"自動保存できませんでした（{source.AutoSaveName}）", ex);
        }
    }

    private bool TryRestore(IAutoSaveSource source, RecoveryItem item)
    {
        try
        {
            return source.RestoreAutoSave(_store.ReadContent(item), item.OriginalPath);
        }
        catch (Exception ex)
        {
            // 中身が壊れている・読めないなど。コピーは残して、次の起動でもう一度選べるようにする
            _logger.Warn($"前回の作業を復元できませんでした（{item.SourceName}）", ex);
            return false;
        }
    }
}

/// <summary>復元の結果。</summary>
/// <param name="RestoredSourceIds">復元できたモードの ID</param>
/// <param name="FailedNames">復元できなかったモードの名前</param>
public sealed record RecoveryOutcome(IReadOnlyList<string> RestoredSourceIds, IReadOnlyList<string> FailedNames)
{
    /// <summary>何もしなかった結果</summary>
    public static RecoveryOutcome Empty { get; } = new(Array.Empty<string>(), Array.Empty<string>());
}

/// <summary>起動時の復元の確認で選んだもの。</summary>
public enum RecoveryChoice
{
    /// <summary>復元する</summary>
    Restore,

    /// <summary>捨てる（復元用コピーを消す）</summary>
    Discard,

    /// <summary>今は開かない（コピーは残し、次の起動でまた聞く）</summary>
    Later,
}
