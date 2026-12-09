using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Layout;

/// <summary>パネルの最初の置き場所と大きさ。</summary>
/// <param name="Id">モードID</param>
/// <param name="Side">置く場所</param>
/// <param name="Size">幅（左右）または高さ（下）。ピクセル。</param>
public sealed record DockPanelPlacement(string Id, DockPanelSide Side, double Size);

/// <summary>
/// 画面の配置（ドッキング）の初期配置と、保存した配置を使えるかの判断（詳細設計書 2.13）。
/// モードは <see cref="IDockPanelMode"/> を実装していればパネル、そうでなければ中央のモード画面（ドキュメント）になる。
/// </summary>
public sealed class DockLayoutPlan
{
    /// <summary>保存する配置の形式の版。保存した版と違うときは初期配置に戻す。</summary>
    public const int CurrentVersion = 1;

    /// <summary>パネルの大きさの下限（ピクセル）</summary>
    public const double MinPanelSize = 160;

    /// <summary>パネルの大きさの上限（ピクセル）</summary>
    public const double MaxPanelSize = 1200;

    /// <summary>パネルの大きさが決められていないときの値（ピクセル）</summary>
    public const double DefaultPanelSize = 300;

    private readonly HashSet<string> _documents;
    private readonly Dictionary<string, DockPanelPlacement> _panels;

    private DockLayoutPlan(IReadOnlyList<string> documentIds, IReadOnlyList<DockPanelPlacement> panels)
    {
        DocumentIds = documentIds;
        Panels = panels;
        _documents = new HashSet<string>(documentIds, StringComparer.Ordinal);
        _panels = panels.ToDictionary(p => p.Id, StringComparer.Ordinal);
    }

    /// <summary>中央に置くモード画面の ID（並び順）</summary>
    public IReadOnlyList<string> DocumentIds { get; }

    /// <summary>パネルにするモードの置き場所（並び順）</summary>
    public IReadOnlyList<DockPanelPlacement> Panels { get; }

    /// <summary>モードの一覧から作る。並びは <see cref="IModeModule.Order"/> の小さい順。</summary>
    /// <exception cref="ArgumentNullException">modes が null。</exception>
    public static DockLayoutPlan Create(IEnumerable<IModeModule> modes)
    {
        ArgumentNullException.ThrowIfNull(modes);
        var documents = new List<string>();
        var panels = new List<DockPanelPlacement>();
        foreach (IModeModule mode in modes.OrderBy(m => m.Order))
        {
            if (mode is IDockPanelMode panel)
            {
                panels.Add(new DockPanelPlacement(mode.Id, panel.DefaultSide, ClampSize(panel.DefaultSize)));
            }
            else
            {
                documents.Add(mode.Id);
            }
        }

        return new DockLayoutPlan(documents, panels);
    }

    /// <summary>パネルの大きさを範囲に収める。NaN・∞ は既定値にする。</summary>
    public static double ClampSize(double size) =>
        double.IsNaN(size) || double.IsInfinity(size) ? DefaultPanelSize : Math.Clamp(size, MinPanelSize, MaxPanelSize);

    /// <summary>中央のモード画面か</summary>
    public bool IsDocument(string? id) => id is not null && _documents.Contains(id);

    /// <summary>パネルか</summary>
    public bool IsPanel(string? id) => id is not null && _panels.ContainsKey(id);

    /// <summary>パネルの置き場所（パネルでなければ null）</summary>
    public DockPanelPlacement? FindPanel(string? id) => id is not null && _panels.TryGetValue(id, out DockPanelPlacement? p) ? p : null;

    /// <summary>保存した配置を使うか。空でなく、形式の版が今と同じときだけ使う。</summary>
    public static bool ShouldRestore(string? savedLayout, int savedVersion) =>
        !string.IsNullOrWhiteSpace(savedLayout) && savedVersion == CurrentVersion;

    /// <summary>保存した配置を読み込むときの確認役を作る。</summary>
    public DockLayoutRestore BeginRestore() => new(this);
}

/// <summary>
/// 保存した配置を読み込むときに、中身（モード）を1つずつ確認し、最後に足りないものを教える。
/// 知らない ID、種類の違う ID（パネルなのにモード画面の場所にあるなど）、2回目以降の同じ ID は受け付けない。
/// </summary>
public sealed class DockLayoutRestore
{
    private readonly DockLayoutPlan _plan;
    private readonly HashSet<string> _accepted = new(StringComparer.Ordinal);

    internal DockLayoutRestore(DockLayoutPlan plan) => _plan = plan;

    /// <summary>読み込んだ中身を受け付けるか。受け付けたものは覚えておく。</summary>
    /// <param name="id">保存されていた ID</param>
    /// <param name="isPanel">パネルの場所に保存されていたか（false はモード画面の場所）</param>
    public bool Accept(string? id, bool isPanel)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        bool kindMatches = isPanel ? _plan.IsPanel(id) : _plan.IsDocument(id);
        return kindMatches && _accepted.Add(id);
    }

    /// <summary>読み込みを終える。足りないモード画面・パネルと、初期配置に戻すべきかを返す。</summary>
    public DockLayoutRepair Finish()
    {
        var missingDocuments = _plan.DocumentIds.Where(id => !_accepted.Contains(id)).ToList();
        var missingPanels = _plan.Panels.Where(p => !_accepted.Contains(p.Id)).ToList();

        // モード画面が1つも読めなかったときは、配置が壊れているとみなして初期配置に戻す
        bool useDefault = _plan.DocumentIds.Count > 0 && missingDocuments.Count == _plan.DocumentIds.Count;
        return new DockLayoutRepair(missingDocuments, missingPanels, useDefault);
    }
}

/// <summary>保存した配置を読み込んだ後に直すこと。</summary>
/// <param name="MissingDocuments">足りないモード画面（中央に足す）</param>
/// <param name="MissingPanels">足りないパネル（最初の置き場所に足す）</param>
/// <param name="UseDefault">読み込んだ配置を捨てて初期配置にするか</param>
public sealed record DockLayoutRepair(
    IReadOnlyList<string> MissingDocuments,
    IReadOnlyList<DockPanelPlacement> MissingPanels,
    bool UseDefault)
{
    /// <summary>直すことがないか</summary>
    public bool IsComplete => !UseDefault && MissingDocuments.Count == 0 && MissingPanels.Count == 0;
}
