using System.IO;
using System.Windows;
using AvalonDock;
using AvalonDock.Layout;
using AvalonDock.Layout.Serialization;
using MusicSoftware.Core.Layout;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.App.Docking;

/// <summary>ドッキングに置く中身（モード1つ分の画面）。</summary>
/// <param name="Module">モード</param>
/// <param name="View">モードの画面</param>
internal sealed record DockItem(IModeModule Module, FrameworkElement View);

/// <summary>
/// モード画面とパネルの配置を作る・保存する・読み込む（詳細設計書 2.13）。
/// どこに何を置くかの判断は Core の <see cref="DockLayoutPlan"/> が行い、ここはドッキング部品（AvalonDock）の部品を組み立てるだけにする。
/// </summary>
internal sealed class DockLayoutBuilder
{
    private readonly DockLayoutPlan _plan;
    private readonly IReadOnlyDictionary<string, DockItem> _items;
    private readonly IAppLogger _logger;

    /// <summary>作成する。</summary>
    public DockLayoutBuilder(DockLayoutPlan plan, IReadOnlyDictionary<string, DockItem> items, IAppLogger logger)
    {
        _plan = plan;
        _items = items;
        _logger = logger;
    }

    /// <summary>初期配置にする（パネルは決められた場所、モード画面は中央にタブで並べる）。</summary>
    public void ApplyDefault(DockingManager manager)
    {
        DetachContents(manager);
        var documents = new LayoutDocumentPane();
        foreach (string id in _plan.DocumentIds)
        {
            documents.Children.Add(CreateDocument(id));
        }

        LayoutAnchorablePane? left = CreatePanelPane(DockPanelSide.Left, vertical: false);
        LayoutAnchorablePane? right = CreatePanelPane(DockPanelSide.Right, vertical: false);
        LayoutAnchorablePane? bottom = CreatePanelPane(DockPanelSide.Bottom, vertical: true);

        var row = new LayoutPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        if (left is not null)
        {
            row.Children.Add(left);
        }

        row.Children.Add(documents);
        if (right is not null)
        {
            row.Children.Add(right);
        }

        LayoutPanel root = row;
        if (bottom is not null)
        {
            root = new LayoutPanel { Orientation = System.Windows.Controls.Orientation.Vertical };
            root.Children.Add(row);
            root.Children.Add(bottom);
        }

        manager.Layout = new LayoutRoot { RootPanel = root };
    }

    /// <summary>
    /// 保存した配置を読み込む。読めないとき・壊れているときは初期配置にする。
    /// 新しく増えたモード（保存時になかったもの）は初期の場所に足す。
    /// </summary>
    /// <returns>保存した配置を使えたら true、初期配置にしたら false</returns>
    public bool Restore(DockingManager manager, string? savedLayout)
    {
        if (savedLayout is null)
        {
            ApplyDefault(manager);
            return false;
        }

        DockLayoutRestore restore = _plan.BeginRestore();
        try
        {
            DetachContents(manager);
            var serializer = new XmlLayoutSerializer(manager);
            serializer.LayoutSerializationCallback += (_, e) =>
            {
                bool isPanel = e.Model is LayoutAnchorable;
                if (!restore.Accept(e.Model.ContentId, isPanel))
                {
                    e.Cancel = true;
                    return;
                }

                DockItem item = _items[e.Model.ContentId];
                e.Content = item.View;
                Configure(e.Model, item);
            };
            using var reader = new StringReader(savedLayout);
            serializer.Deserialize(reader);
        }
        catch (Exception ex)
        {
            _logger.Warn("画面の配置を読み込めなかったため、初期配置にします", ex);
            ApplyDefault(manager);
            return false;
        }

        DockLayoutRepair repair = restore.Finish();
        if (repair.UseDefault)
        {
            _logger.Warn("保存した画面の配置にモード画面がなかったため、初期配置にします");
            ApplyDefault(manager);
            return false;
        }

        AddMissing(manager, repair);
        return true;
    }

    /// <summary>今の配置を書き出す（終了時に設定へ保存する）。</summary>
    public static string Save(DockingManager manager)
    {
        using var writer = new StringWriter();
        new XmlLayoutSerializer(manager).Serialize(writer);
        return writer.ToString();
    }

    /// <summary>配置の中から、モードの画面を持つ部品を探す。</summary>
    public static LayoutContent? Find(DockingManager manager, string modeId) =>
        manager.Layout?.Descendents().OfType<LayoutContent>().FirstOrDefault(c => c.ContentId == modeId);

    private void AddMissing(DockingManager manager, DockLayoutRepair repair)
    {
        if (repair.MissingDocuments.Count > 0)
        {
            LayoutDocumentPane? pane = manager.Layout.Descendents().OfType<LayoutDocumentPane>().FirstOrDefault();
            if (pane is null)
            {
                pane = new LayoutDocumentPane();
                manager.Layout.RootPanel.Children.Add(pane);
            }

            foreach (string id in repair.MissingDocuments)
            {
                pane.Children.Add(CreateDocument(id));
            }
        }

        foreach (DockPanelPlacement placement in repair.MissingPanels)
        {
            LayoutAnchorable panel = CreatePanel(placement);
            panel.AddToLayout(manager, placement.Side switch
            {
                DockPanelSide.Right => AnchorableShowStrategy.Right,
                DockPanelSide.Bottom => AnchorableShowStrategy.Bottom,
                _ => AnchorableShowStrategy.Left,
            });
        }
    }

    private LayoutAnchorablePane? CreatePanelPane(DockPanelSide side, bool vertical)
    {
        List<DockPanelPlacement> panels = _plan.Panels.Where(p => p.Side == side).ToList();
        if (panels.Count == 0)
        {
            return null;
        }

        var pane = new LayoutAnchorablePane();
        double size = panels.Max(p => p.Size);
        if (vertical)
        {
            pane.DockHeight = new GridLength(size);
        }
        else
        {
            pane.DockWidth = new GridLength(size);
        }

        foreach (DockPanelPlacement placement in panels)
        {
            pane.Children.Add(CreatePanel(placement));
        }

        return pane;
    }

    private LayoutDocument CreateDocument(string id)
    {
        DockItem item = _items[id];
        var document = new LayoutDocument { ContentId = id, Content = item.View };
        Configure(document, item);
        return document;
    }

    private LayoutAnchorable CreatePanel(DockPanelPlacement placement)
    {
        DockItem item = _items[placement.Id];
        var panel = new LayoutAnchorable
        {
            ContentId = placement.Id,
            Content = item.View,
            FloatingWidth = placement.Size,
            FloatingHeight = Math.Max(placement.Size, 480),
            AutoHideWidth = placement.Size,
            AutoHideHeight = placement.Size,
        };
        Configure(panel, item);
        return panel;
    }

    // 保存値に左右されない設定（名前・閉じられないこと）を付け直す
    private static void Configure(LayoutContent content, DockItem item)
    {
        content.Title = item.Module.DisplayName;
        content.ToolTip = item.Module.Description;
        content.CanFloat = true;

        // モード画面は閉じない（消えると戻せないため）。パネルの × は「隠す」になり、表示メニューで戻せる
        content.CanClose = false;
        if (content is LayoutAnchorable panel)
        {
            panel.CanHide = true;
            panel.CanAutoHide = true;
        }
    }

    // 作り直す前に、古い配置から画面を外す（同じ画面を2か所に置けないため）
    private static void DetachContents(DockingManager manager)
    {
        if (manager.Layout is null)
        {
            return;
        }

        foreach (LayoutContent content in manager.Layout.Descendents().OfType<LayoutContent>().ToList())
        {
            content.Content = null;
        }
    }
}
