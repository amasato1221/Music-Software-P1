using Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using MusicSoftware.App.Avalonia;
using MusicSoftware.App.Avalonia.Docking;
using MusicSoftware.Core.Layout;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.App.Avalonia.Tests;

public class DockLayoutBuilderTests
{
    // モード画面 2 つ（a・b）と、左・右・下のパネル（l・r・d）
    private static (DockLayoutBuilder Builder, ListLogger Logger, Dictionary<string, DockItem> Items) Create(bool withAllSides = true)
    {
        var modules = new List<IModeModule>
        {
            new PlainModule("a", 10),
            new PlainModule("b", 20),
            Panel("l", DockPanelSide.Left, 320),
        };
        if (withAllSides)
        {
            modules.Add(Panel("r", DockPanelSide.Right, 240));
            modules.Add(Panel("d", DockPanelSide.Bottom, 200));
        }

        var items = modules.ToDictionary(m => m.Id, m => new DockItem(m, new TextBlock { Text = m.Id }));
        var logger = new ListLogger();
        var builder = new DockLayoutBuilder(DockLayoutPlan.Create(modules), items, logger, new Dock.Model.Mvvm.Factory());
        return (builder, logger, items);
    }

    private static IModeModule Panel(string id, DockPanelSide side, double size) =>
        new PreparingPanelModule(new PlaceholderModeModule(id, id, string.Empty, 100), side, size);

    private static IProportionalDock Top(IRootDock root) => (IProportionalDock)root.VisibleDockables![0];

    private static IEnumerable<IDockable> Children(IDock dock) => dock.VisibleDockables!.Where(d => d is not IProportionalDockSplitter);

    [Fact]
    public void 初期配置はパネルを決めた場所にモード画面を中央に置く() => Ui.Run(() =>
    {
        IRootDock root = Create().Builder.CreateDefault();
        IProportionalDock column = Top(root);
        Assert.Equal(Orientation.Vertical, column.Orientation);
        List<IDockable> rows = Children(column).ToList();
        var row = (IProportionalDock)rows[0];
        var bottom = (IToolDock)rows[1];
        Assert.Equal(Alignment.Bottom, bottom.Alignment);
        Assert.Equal(DockProportions.FromSize(200, DockProportions.ReferenceHeight), bottom.Proportion, 6);
        List<IDockable> parts = Children(row).ToList();
        Assert.Equal(Alignment.Left, ((IToolDock)parts[0]).Alignment);
        Assert.Equal(320.0 / 1200, parts[0].Proportion, 6);
        Assert.Equal(new[] { "a", "b" }, ((IDocumentDock)parts[1]).VisibleDockables!.OfType<ModeDocument>().Select(d => d.Module.Id));
        Assert.Equal(Alignment.Right, ((IToolDock)parts[2]).Alignment);
        Assert.Equal("a", ((ModeDocument)((IDocumentDock)parts[1]).ActiveDockable!).Module.Id);
    });

    [Fact]
    public void 保存した配置を同じ形で読み戻す() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create();
        IRootDock first = builder.CreateDefault();
        var docs = (IDocumentDock)DockLayoutBuilder.AllDockables(first).OfType<IDocumentDock>().Single();
        docs.ActiveDockable = docs.VisibleDockables![1];
        DockLayoutState state = DockLayoutBuilder.Capture(first);
        IRootDock second = builder.Restore(DockLayoutState.FromJson(state.ToJson()), first, out bool restored);
        Assert.True(restored);
        Assert.Equal(state.ToJson(), DockLayoutBuilder.Capture(second).ToJson());
        Assert.Equal("b", ((ModeDocument)DockLayoutBuilder.AllDockables(second).OfType<IDocumentDock>().Single().ActiveDockable!).Module.Id);

        // 作り直す前の配置からは画面を外す
        Assert.All(DockLayoutBuilder.AllDockables(first).OfType<IModeDockable>(), d => Assert.Null(d.View));
        Assert.All(DockLayoutBuilder.AllDockables(second).OfType<IModeDockable>(), d => Assert.NotNull(d.View));
    });

    [Fact]
    public void 保存がないか使えなければ初期配置() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create();
        builder.Restore(null, null, out bool restored);
        Assert.False(restored);
        builder.Restore(new DockLayoutState { Root = new DockNodeState(), Version = 0 }, null, out restored);
        Assert.False(restored);
    });

    [Fact]
    public void モード画面が読めなければ初期配置にしてログに残す() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, ListLogger logger, _) = Create();
        var state = new DockLayoutState
        {
            Root = new DockNodeState
            {
                Kind = DockNodeKind.Row,
                Children = new()
                {
                    new DockNodeState { Kind = DockNodeKind.Panels, Ids = new() { "l" } },
                    new DockNodeState { Kind = DockNodeKind.Documents, Ids = new() { "ない", "l" } },
                },
            },
        };
        IRootDock root = builder.Restore(state, null, out bool restored);
        Assert.False(restored);
        Assert.Contains("W 保存した画面の配置にモード画面がなかったため、初期配置にします", logger.Lines);
        Assert.Equal(5, DockLayoutBuilder.AllDockables(root).OfType<IModeDockable>().Count());
    });

    [Fact]
    public void 中身が空なら初期配置() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create(withAllSides: false);
        var state = new DockLayoutState
        {
            Root = new DockNodeState { Kind = DockNodeKind.Column, Children = new() { new DockNodeState { Kind = DockNodeKind.Row } } },
        };
        builder.Restore(state, null, out bool restored);
        Assert.False(restored);
    });

    [Fact]
    public void 足りないモード画面とパネルを足す() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create();

        // 縦の並べ方の中にモード画面 a だけ（割合は使えない値）。b・l・r・d が足りない
        var state = new DockLayoutState
        {
            Root = new DockNodeState
            {
                Kind = DockNodeKind.Column,
                Proportion = 5,
                Children = new() { new DockNodeState { Kind = DockNodeKind.Documents, Ids = new() { "a", "a" }, ActiveId = "ない" } },
            },
        };
        IRootDock root = builder.Restore(state, null, out bool restored);
        Assert.True(restored);
        IProportionalDock column = Top(root);
        Assert.True(double.IsNaN(column.Proportion));
        var row = (IProportionalDock)Children(column).First();
        Assert.Equal(Orientation.Horizontal, row.Orientation);
        IDocumentDock docs = DockLayoutBuilder.AllDockables(root).OfType<IDocumentDock>().Single();
        Assert.Equal(new[] { "a", "b" }, docs.VisibleDockables!.OfType<ModeDocument>().Select(d => d.Module.Id));
        Assert.Equal("a", ((ModeDocument)docs.ActiveDockable!).Module.Id);
        Assert.Equal(new[] { "l", "a", "b", "r", "d" }.OrderBy(x => x), DockLayoutBuilder.AllDockables(root).OfType<IModeDockable>().Select(d => d.Module.Id).OrderBy(x => x));
    });

    [Fact]
    public void 横の並べ方があればそこへパネルを足す() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create();
        var state = new DockLayoutState
        {
            Root = new DockNodeState
            {
                Kind = DockNodeKind.Column,
                Children = new()
                {
                    new DockNodeState { Kind = DockNodeKind.Row, Children = new() { new DockNodeState { Kind = DockNodeKind.Documents, Ids = new() { "a", "b" } } } },
                    new DockNodeState { Kind = DockNodeKind.Panels, Ids = new() { "d" }, Proportion = 0.3 },
                },
            },
        };
        IRootDock root = builder.Restore(state, null, out _);
        var row = (IProportionalDock)Children(Top(root)).First();
        Assert.Equal(3, Children(row).Count()); // 左のパネル・モード画面・右のパネル
    });

    [Fact]
    public void モード画面のまとまりだけでも読める() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create(withAllSides: false);
        var state = new DockLayoutState { Root = new DockNodeState { Kind = DockNodeKind.Documents, Ids = new() { "b", "a" } } };
        IRootDock root = builder.Restore(state, null, out bool restored);
        Assert.True(restored);
        Assert.Equal(Orientation.Horizontal, Top(root).Orientation);
        Assert.Equal(2, Children(Top(root)).Count());
    });

    [Fact]
    public void 隠したパネルは最初の場所に置いて隠す() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create(withAllSides: false);
        var state = new DockLayoutState
        {
            Root = new DockNodeState { Kind = DockNodeKind.Row, Children = new() { new DockNodeState { Kind = DockNodeKind.Documents, Ids = new() { "a", "b" } } } },
            HiddenPanels = new() { "l", "ない", "a" },
        };
        IRootDock root = builder.Restore(state, null, out _);
        Assert.Equal(new[] { "l" }, root.HiddenDockables!.OfType<ModePanel>().Select(p => p.Module.Id));
        Assert.Equal(new[] { "l" }, DockLayoutBuilder.Capture(root).HiddenPanels);
        Assert.NotNull(DockLayoutBuilder.Find(root, "l"));
        Assert.Null(DockLayoutBuilder.Find(root, "ない"));
    });

    [Fact]
    public void 表示中のパネルは隠したパネルに数えない() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create(withAllSides: false);
        var state = new DockLayoutState
        {
            Root = new DockNodeState
            {
                Kind = DockNodeKind.Row,
                Children = new()
                {
                    new DockNodeState { Kind = DockNodeKind.Panels, Ids = new() { "l" } },
                    new DockNodeState { Kind = DockNodeKind.Documents, Ids = new() { "a", "b" } },
                },
            },
            HiddenPanels = new() { "l" },
        };
        IRootDock root = builder.Restore(state, null, out _);
        Assert.Empty(root.HiddenDockables ?? new List<IDockable>());
    });

    [Fact]
    public void 書き出すとき中身のない部品は書かない() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create(withAllSides: false);
        IRootDock root = builder.CreateDefault();
        var empty = builder.Factory.CreateRootDock();
        Assert.Null(DockLayoutBuilder.Capture(empty).Root);
        Assert.Empty(DockLayoutBuilder.Capture(empty).HiddenPanels);

        // 空の並べ方・空のまとまりを足しても書き出さない
        IProportionalDock top = Top(root);
        IProportionalDock emptyRow = builder.Factory.CreateProportionalDock();
        IToolDock emptyTools = builder.Factory.CreateToolDock();
        emptyTools.VisibleDockables = builder.Factory.CreateList<IDockable>();
        top.VisibleDockables!.Add(emptyRow);
        top.VisibleDockables.Add(emptyTools);
        DockNodeState captured = DockLayoutBuilder.Capture(root).Root!;
        Assert.Equal(2, captured.Children!.Count);
    });

    [Fact]
    public void 切り離したウィンドウと自動で隠したものも探す() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, Dictionary<string, DockItem> items) = Create(withAllSides: false);
        IRootDock root = builder.CreateDefault();
        var floatingRoot = builder.Factory.CreateRootDock();
        var floatingPanel = new ModePanel(items["l"]);
        floatingRoot.VisibleDockables = builder.Factory.CreateList<IDockable>(floatingPanel);
        IDockWindow window = builder.Factory.CreateDockWindow();
        window.Layout = floatingRoot;
        root.Windows = builder.Factory.CreateList(window);
        var pinned = new ModePanel(items["l"]);
        root.LeftPinnedDockables = builder.Factory.CreateList<IDockable>(pinned);
        root.Windows.Add(builder.Factory.CreateDockWindow()); // 中身のないウィンドウ
        List<IDockable> all = DockLayoutBuilder.AllDockables(root).ToList();
        Assert.Contains(floatingPanel, all);
        Assert.Contains(pinned, all);
    });

    [Fact]
    public void 中身の一覧がないまとまりと選択のないまとまりを読み書きする() => Ui.Run(() =>
    {
        (DockLayoutBuilder builder, _, _) = Create();
        IRootDock root = builder.CreateDefault();
        List<IToolDock> tools = DockLayoutBuilder.AllDockables(root).OfType<IToolDock>().ToList();
        tools[0].VisibleDockables = null; // 一覧がない → 保存しない
        tools[1].ActiveDockable = null; // 選んだものがない → 選択なしで保存
        DockLayoutState state = DockLayoutBuilder.Capture(root);
        List<DockNodeState> panels = Nodes(state.Root!).Where(n => n.Kind == DockNodeKind.Panels).ToList();
        Assert.Equal(tools.Count - 1, panels.Count);
        Assert.Contains(panels, p => p.ActiveId is null);

        // 一覧（Ids）のないまとまりは読まず、足りないパネルとして足す
        var broken = new DockLayoutState
        {
            Root = new DockNodeState
            {
                Kind = DockNodeKind.Row,
                Children = new()
                {
                    new DockNodeState { Kind = DockNodeKind.Panels, Ids = null },
                    new DockNodeState { Kind = DockNodeKind.Documents, Ids = new() { "a", "b" } },
                },
            },
        };
        IRootDock restored = builder.Restore(broken, null, out bool ok);
        Assert.True(ok);
        Assert.Equal(new[] { "a", "b", "d", "l", "r" }, DockLayoutBuilder.AllDockables(restored).OfType<IModeDockable>().Select(d => d.Module.Id).OrderBy(x => x));
    });

    private static IEnumerable<DockNodeState> Nodes(DockNodeState node) =>
        new[] { node }.Concat((node.Children ?? new List<DockNodeState>()).SelectMany(Nodes));
}
