using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using MusicSoftware.Core.Layout;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.App.Avalonia.Docking;

/// <summary>
/// モード画面とパネルの配置を作る・保存する・読み込む（WPF 版の DockLayoutBuilder と同じ役割、詳細設計書 2.13）。
/// どこに何を置くかの判断は Core の <see cref="DockLayoutPlan"/> が行い、ここはドッキング部品（Dock）の部品を組み立てるだけにする。
/// </summary>
internal sealed class DockLayoutBuilder
{
    private readonly DockLayoutPlan _plan;
    private readonly IReadOnlyDictionary<string, DockItem> _items;
    private readonly IAppLogger _logger;

    /// <summary>作成する。</summary>
    public DockLayoutBuilder(DockLayoutPlan plan, IReadOnlyDictionary<string, DockItem> items, IAppLogger logger, Factory factory)
    {
        _plan = plan;
        _items = items;
        _logger = logger;
        Factory = factory;
    }

    /// <summary>部品を作る道具（パネルの × は「隠す」にする）</summary>
    public Factory Factory { get; }

    /// <summary>初期配置を作る（パネルは決められた場所、モード画面は中央にタブで並べる）。</summary>
    public IRootDock CreateDefault(IRootDock? previous = null)
    {
        Detach(previous);
        IDocumentDock documents = CreateDocumentDock(_plan.DocumentIds.Select(id => (IDockable)new ModeDocument(_items[id])).ToList());
        IProportionalDock container = CreateRow(Array.Empty<IDockable>());
        Insert(container, documents, atStart: false);
        foreach (DockPanelSide side in new[] { DockPanelSide.Left, DockPanelSide.Right, DockPanelSide.Bottom })
        {
            List<DockPanelPlacement> panels = _plan.Panels.Where(p => p.Side == side).ToList();
            if (panels.Count > 0)
            {
                container = AddPanelGroup(container, CreatePanelDock(side, panels.Max(p => p.Size), panels.Select(p => (IDockable)new ModePanel(_items[p.Id])).ToList()), side);
            }
        }

        return CreateRoot(container);
    }

    /// <summary>
    /// 保存した配置を読み込む。保存がない・読めない・モード画面が1つもないときは初期配置にする。
    /// 新しく増えたモード（保存時になかったもの）と、切り離していた・自動で隠していたものは最初の場所に足す。
    /// </summary>
    /// <param name="state">保存した配置</param>
    /// <param name="previous">今の配置（画面を外してから作り直す）</param>
    /// <param name="restored">保存した配置を使えたら true、初期配置にしたら false</param>
    public IRootDock Restore(DockLayoutState? state, IRootDock? previous, out bool restored)
    {
        restored = false;
        if (state is not { IsUsable: true })
        {
            return CreateDefault(previous);
        }

        Detach(previous);
        DockLayoutRestore restore = _plan.BeginRestore();
        IDockable? built = Build(state.Root!, restore);
        var hidden = new List<string>();
        foreach (string id in state.HiddenPanels)
        {
            if (_items.ContainsKey(id) && restore.Accept(id, isPanel: true))
            {
                hidden.Add(id);
            }
        }

        DockLayoutRepair repair = restore.Finish();
        if (repair.UseDefault || built is null)
        {
            _logger.Warn("保存した画面の配置にモード画面がなかったため、初期配置にします");
            return CreateDefault();
        }

        IProportionalDock container = built as IProportionalDock ?? WrapInRow(built);
        container = AddMissing(container, repair, hidden);
        IRootDock root = CreateRoot(container);

        // 隠していたパネルは最初の場所に置いてから隠す（表示メニューで同じ場所に戻せるように）
        foreach (string id in hidden)
        {
            if (Find(root, id) is ModePanel panel)
            {
                Factory.HideDockable(panel);
            }
        }

        restored = true;
        return root;
    }

    /// <summary>今の配置を保存用の形にする。</summary>
    public static DockLayoutState Capture(IRootDock root)
    {
        var state = new DockLayoutState();
        IDockable? top = root.VisibleDockables?.FirstOrDefault();
        state.Root = top is null ? null : CaptureNode(top);
        state.HiddenPanels = root.HiddenDockables?.OfType<ModePanel>().Select(p => p.Id).ToList() ?? new List<string>();
        return state;
    }

    /// <summary>配置の中（隠したもの・自動で隠したもの・切り離したウィンドウも含む）から、モードの中身を探す。</summary>
    public static IModeDockable? Find(IRootDock root, string modeId) =>
        AllDockables(root).OfType<IModeDockable>().FirstOrDefault(d => d.Module.Id == modeId);

    /// <summary>配置の中のすべての部品（隠したもの・自動で隠したもの・切り離したウィンドウの中も含む）。</summary>
    public static IEnumerable<IDockable> AllDockables(IRootDock root)
    {
        IEnumerable<IDockable> lists = Enumerate(root.VisibleDockables)
            .Concat(Enumerate(root.HiddenDockables))
            .Concat(Enumerate(root.LeftPinnedDockables))
            .Concat(Enumerate(root.RightPinnedDockables))
            .Concat(Enumerate(root.TopPinnedDockables))
            .Concat(Enumerate(root.BottomPinnedDockables));
        foreach (IDockable dockable in lists)
        {
            yield return dockable;
        }

        foreach (IDockWindow window in root.Windows ?? Enumerable.Empty<IDockWindow>())
        {
            if (window.Layout is IRootDock windowRoot)
            {
                foreach (IDockable dockable in AllDockables(windowRoot))
                {
                    yield return dockable;
                }
            }
        }
    }

    private static IEnumerable<IDockable> Enumerate(IEnumerable<IDockable>? list)
    {
        foreach (IDockable dockable in list ?? Enumerable.Empty<IDockable>())
        {
            yield return dockable;
            if (dockable is IDock dock)
            {
                foreach (IDockable child in Enumerate(dock.VisibleDockables))
                {
                    yield return child;
                }
            }
        }
    }

    private static DockNodeState? CaptureNode(IDockable dockable)
    {
        switch (dockable)
        {
            case IProportionalDock row:
                List<DockNodeState> children = (row.VisibleDockables ?? new List<IDockable>())
                    .Select(CaptureNode).OfType<DockNodeState>().ToList();
                return children.Count == 0 ? null : new DockNodeState
                {
                    Kind = row.Orientation == Orientation.Vertical ? DockNodeKind.Column : DockNodeKind.Row,
                    Proportion = row.Proportion,
                    Children = children,
                };
            case IDocumentDock or IToolDock:
                var dock = (IDock)dockable;
                List<string> ids = (dock.VisibleDockables ?? new List<IDockable>()).OfType<IModeDockable>().Select(d => d.Module.Id).ToList();
                return ids.Count == 0 ? null : new DockNodeState
                {
                    Kind = dockable is IDocumentDock ? DockNodeKind.Documents : DockNodeKind.Panels,
                    Proportion = dock.Proportion,
                    Ids = ids,
                    ActiveId = (dock.ActiveDockable as IModeDockable)?.Module.Id,
                };
            default:
                return null; // 境目（スプリッター）など
        }
    }

    private IDockable? Build(DockNodeState node, DockLayoutRestore restore)
    {
        switch (node.Kind)
        {
            case DockNodeKind.Row or DockNodeKind.Column:
                List<IDockable> children = (node.Children ?? new List<DockNodeState>())
                    .Select(c => Build(c, restore)).OfType<IDockable>().ToList();
                if (children.Count == 0)
                {
                    return null;
                }

                IProportionalDock dock = node.Kind == DockNodeKind.Column ? CreateColumn(children) : CreateRow(children);
                dock.Proportion = DockProportions.Sanitize(node.Proportion);
                return dock;
            default:
                bool isPanel = node.Kind == DockNodeKind.Panels;
                List<IDockable> items = (node.Ids ?? new List<string>())
                    .Where(id => _items.ContainsKey(id) && restore.Accept(id, isPanel))
                    .Select(id => isPanel ? (IDockable)new ModePanel(_items[id]) : new ModeDocument(_items[id]))
                    .ToList();
                if (items.Count == 0)
                {
                    return null;
                }

                IDock group = isPanel ? CreatePanelDock(DockPanelSide.Left, double.NaN, items) : CreateDocumentDock(items);
                group.Proportion = DockProportions.Sanitize(node.Proportion);
                group.ActiveDockable = items.FirstOrDefault(i => ((IModeDockable)i).Module.Id == node.ActiveId) ?? items[0];
                return group;
        }
    }

    private IProportionalDock AddMissing(IProportionalDock container, DockLayoutRepair repair, IReadOnlyList<string> hidden)
    {
        if (repair.MissingDocuments.Count > 0)
        {
            // 読み込めたモード画面が 1 つ以上ある（なければ初期配置にしている）ので、モード画面のまとまりは必ずある
            IDocumentDock existing = Enumerate(container.VisibleDockables).OfType<IDocumentDock>().First();
            foreach (string id in repair.MissingDocuments)
            {
                existing.VisibleDockables!.Add(new ModeDocument(_items[id]));
            }
        }

        IEnumerable<DockPanelPlacement> panels = repair.MissingPanels
            .Concat(hidden.Select(id => _plan.FindPanel(id)).OfType<DockPanelPlacement>());
        foreach (DockPanelPlacement placement in panels)
        {
            container = AddPanelGroup(container, CreatePanelDock(placement.Side, placement.Size, new List<IDockable> { new ModePanel(_items[placement.Id]) }), placement.Side);
        }

        return container;
    }

    /// <summary>
    /// パネルのまとまりを横（左・右）または下に足す。向きの合う並べ方がなければ、今の配置を包む並べ方を作る。
    /// </summary>
    private IProportionalDock AddPanelGroup(IProportionalDock container, IDock group, DockPanelSide side)
    {
        if (side == DockPanelSide.Bottom)
        {
            IProportionalDock column = container.Orientation == Orientation.Vertical ? container : CreateColumn(new List<IDockable> { container });
            Insert(column, group, atStart: false);
            return column;
        }

        IProportionalDock row = container.Orientation == Orientation.Horizontal
            ? container
            : container.VisibleDockables!.OfType<IProportionalDock>().FirstOrDefault(d => d.Orientation == Orientation.Horizontal)
              ?? WrapInRowInside(container);
        Insert(row, group, atStart: side == DockPanelSide.Left);
        return container;
    }

    // 縦の並べ方の先頭の中身を横の並べ方で包み、その横の並べ方を返す
    private IProportionalDock WrapInRowInside(IProportionalDock column)
    {
        IList<IDockable> list = column.VisibleDockables!;
        IDockable first = list[0];
        IProportionalDock row = CreateRow(new List<IDockable> { first });
        row.Proportion = first.Proportion;
        first.Proportion = double.NaN;
        list[0] = row;
        return row;
    }

    private IProportionalDock WrapInRow(IDockable dockable)
    {
        IProportionalDock row = CreateRow(new List<IDockable> { dockable });
        return row;
    }

    // 並べ方に中身を足す（中身の間には境目を入れる）
    private void Insert(IProportionalDock dock, IDockable item, bool atStart)
    {
        IList<IDockable> list = dock.VisibleDockables!; // ここで作る並べ方は必ず一覧を持つ
        if (list.Count == 0)
        {
            list.Add(item);
            return;
        }

        if (atStart)
        {
            list.Insert(0, Factory.CreateProportionalDockSplitter());
            list.Insert(0, item);
        }
        else
        {
            list.Add(Factory.CreateProportionalDockSplitter());
            list.Add(item);
        }
    }

    private IProportionalDock CreateRow(IReadOnlyList<IDockable> children) => CreateProportional(Orientation.Horizontal, children);

    private IProportionalDock CreateColumn(IReadOnlyList<IDockable> children) => CreateProportional(Orientation.Vertical, children);

    private IProportionalDock CreateProportional(Orientation orientation, IReadOnlyList<IDockable> children)
    {
        IProportionalDock dock = Factory.CreateProportionalDock();
        dock.Orientation = orientation;
        dock.VisibleDockables = Factory.CreateList<IDockable>();
        foreach (IDockable child in children)
        {
            Insert(dock, child, atStart: false);
        }

        return dock;
    }

    private IDocumentDock CreateDocumentDock(IReadOnlyList<IDockable> documents)
    {
        IDocumentDock dock = Factory.CreateDocumentDock();
        dock.Id = "documents";
        dock.CanCreateDocument = false;
        dock.IsCollapsable = false;
        dock.VisibleDockables = Factory.CreateList(documents.ToArray());
        dock.ActiveDockable = documents.FirstOrDefault();
        return dock;
    }

    private IToolDock CreatePanelDock(DockPanelSide side, double size, IReadOnlyList<IDockable> panels)
    {
        IToolDock dock = Factory.CreateToolDock();
        dock.Id = "panels-" + side.ToString().ToLowerInvariant();
        dock.Alignment = side switch
        {
            DockPanelSide.Right => Alignment.Right,
            DockPanelSide.Bottom => Alignment.Bottom,
            _ => Alignment.Left,
        };
        dock.Proportion = double.IsNaN(size)
            ? double.NaN
            : DockProportions.FromSize(size, side == DockPanelSide.Bottom ? DockProportions.ReferenceHeight : DockProportions.ReferenceWidth);
        dock.VisibleDockables = Factory.CreateList(panels.ToArray());
        dock.ActiveDockable = panels.FirstOrDefault();
        return dock;
    }

    private IRootDock CreateRoot(IProportionalDock container)
    {
        IRootDock root = Factory.CreateRootDock();
        root.Id = "root";
        root.IsCollapsable = false;
        root.VisibleDockables = Factory.CreateList<IDockable>(container);
        root.ActiveDockable = container;
        root.DefaultDockable = container;
        Factory.InitLayout(root);
        return root;
    }

    // 作り直す前に、古い配置から画面を外す（同じ画面を2か所に置けないため）
    private static void Detach(IRootDock? previous)
    {
        if (previous is null)
        {
            return;
        }

        foreach (IModeDockable dockable in AllDockables(previous).OfType<IModeDockable>())
        {
            dockable.View = null;
        }
    }
}
