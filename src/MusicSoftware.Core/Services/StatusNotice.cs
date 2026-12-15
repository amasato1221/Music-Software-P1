namespace MusicSoftware.Core.Services;

/// <summary>お知らせの種類（詳細設計書 2.24）。</summary>
public enum StatusKind
{
    /// <summary>情報（操作の結果など）。一定時間で消える。</summary>
    Info,

    /// <summary>注意（読み飛ばした・一部が使えないなど、続けられるが知っておくべきこと）。閉じるまで残る。</summary>
    Warning,

    /// <summary>失敗（頼んだ操作ができなかった）。閉じるまで残る。</summary>
    Error,
}

/// <summary>お知らせに付ける「次の行動」のボタン（「設定を開く」など）。</summary>
/// <param name="Label">ボタンの文字</param>
/// <param name="Execute">押したときの処理</param>
public sealed record StatusAction(string Label, Action Execute);

/// <summary>ステータスバーに出すお知らせ1件。</summary>
/// <param name="Message">1行の文</param>
/// <param name="Kind">種類</param>
/// <param name="Detail">履歴で読める詳しい内容（ファイル名の一覧など）。なければ null</param>
/// <param name="Action">次の行動のボタン。なければ null</param>
public sealed record StatusNotice(string Message, StatusKind Kind = StatusKind.Info, string? Detail = null, StatusAction? Action = null)
{
    /// <summary>詳しい内容に並べる最大の行数（多すぎる一覧は残りの件数だけ書く）</summary>
    public const int MaxDetailLines = 50;

    /// <summary>閉じるまで残すか（注意と失敗）</summary>
    public bool IsSticky => Kind != StatusKind.Info;

    /// <summary>
    /// 名前の一覧を詳しい内容の文にする（1行に1つ「・名前」）。<see cref="MaxDetailLines"/> を超えた分は「ほか N 件」とまとめる。
    /// 一覧が空なら null。
    /// </summary>
    /// <param name="items">名前（ファイル名など）</param>
    public static string? ListDetail(IEnumerable<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        List<string> all = items.ToList();
        if (all.Count == 0)
        {
            return null;
        }

        IEnumerable<string> lines = all.Take(MaxDetailLines).Select(s => "・" + s);
        if (all.Count > MaxDetailLines)
        {
            lines = lines.Append($"ほか {all.Count - MaxDetailLines} 件");
        }

        return string.Join("\n", lines);
    }

    /// <summary>種類の名前（「情報」「注意」「失敗」）。読み上げと履歴に使う。</summary>
    public static string KindText(StatusKind kind) => kind switch
    {
        StatusKind.Warning => "注意",
        StatusKind.Error => "失敗",
        _ => "情報",
    };

    /// <summary>種類の記号（情報は空、注意は ⚠、失敗は ✖）。</summary>
    public static string KindIcon(StatusKind kind) => kind switch
    {
        StatusKind.Warning => "⚠",
        StatusKind.Error => "✖",
        _ => string.Empty,
    };
}

/// <summary>お知らせの履歴の1行。</summary>
/// <param name="Time">表示した時刻</param>
/// <param name="Notice">お知らせ</param>
public sealed record StatusHistoryEntry(DateTimeOffset Time, StatusNotice Notice)
{
    /// <summary>時刻の表示（この PC の時刻で 時:分:秒）</summary>
    public string TimeText => Time.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>種類</summary>
    public StatusKind Kind => Notice.Kind;

    /// <summary>種類の名前</summary>
    public string KindText => StatusNotice.KindText(Notice.Kind);

    /// <summary>種類の記号（情報は「・」）</summary>
    public string KindIcon => Notice.Kind == StatusKind.Info ? "・" : StatusNotice.KindIcon(Notice.Kind);

    /// <summary>1行の文</summary>
    public string Message => Notice.Message;

    /// <summary>詳しい内容（なければ空文字）</summary>
    public string Detail => Notice.Detail ?? string.Empty;

    /// <summary>詳しい内容があるか</summary>
    public bool HasDetail => !string.IsNullOrEmpty(Notice.Detail);

    /// <summary>ボタンの文字（なければ空文字）</summary>
    public string ActionLabel => Notice.Action?.Label ?? string.Empty;

    /// <summary>ボタンがあるか</summary>
    public bool HasAction => Notice.Action is not null;
}

/// <summary>
/// お知らせの履歴（新しい順、直近 <see cref="Capacity"/> 件）。アプリを閉じると消える（保存しない）。
/// 画面のスレッドから使う。
/// </summary>
public sealed class StatusHistory
{
    /// <summary>残す件数</summary>
    public const int Capacity = 50;

    private readonly List<StatusHistoryEntry> _entries = new();

    /// <summary>履歴（新しい順）</summary>
    public IReadOnlyList<StatusHistoryEntry> Entries => _entries;

    /// <summary>履歴が変わった</summary>
    public event EventHandler? Changed;

    /// <summary>先頭（いちばん新しい位置）に足す。<see cref="Capacity"/> を超えたら古いものから消す。</summary>
    public void Add(StatusHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entries.Insert(0, entry);
        if (_entries.Count > Capacity)
        {
            _entries.RemoveRange(Capacity, _entries.Count - Capacity);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>すべて消す。</summary>
    public void Clear()
    {
        _entries.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
