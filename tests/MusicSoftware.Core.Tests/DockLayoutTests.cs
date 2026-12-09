using MusicSoftware.Core.Layout;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests;

/// <summary>画面の配置（ドッキング）の初期配置と、保存した配置の確認（U-DK-01〜。詳細設計書 2.13）。</summary>
public class DockLayoutTests
{
    private static DockLayoutPlan Plan() => DockLayoutPlan.Create(new IModeModule[]
    {
        new FakeMode("seq", 30),
        new FakePanelMode("browser", 70, DockPanelSide.Left, 320),
        new FakeMode("player", 10),
        new FakePanelMode("mixer", 80, DockPanelSide.Bottom, 5000),
        new FakePanelMode("info", 75, DockPanelSide.Right, double.NaN),
    });

    [Fact]
    public void U_DK_01_モードをOrder順にモード画面とパネルへ分ける()
    {
        DockLayoutPlan plan = Plan();
        Assert.Equal(new[] { "player", "seq" }, plan.DocumentIds);
        Assert.Equal(new[] { "browser", "info", "mixer" }, plan.Panels.Select(p => p.Id));
        Assert.Equal(new DockPanelPlacement("browser", DockPanelSide.Left, 320), plan.Panels[0]);
        Assert.Equal(DockLayoutPlan.DefaultPanelSize, plan.Panels[1].Size);   // NaN は既定値
        Assert.Equal(DockLayoutPlan.MaxPanelSize, plan.Panels[2].Size);       // 上限で止める
        Assert.Throws<ArgumentNullException>(() => DockLayoutPlan.Create(null!));
    }

    [Theory]
    [InlineData(double.NaN, DockLayoutPlan.DefaultPanelSize)]
    [InlineData(double.PositiveInfinity, DockLayoutPlan.DefaultPanelSize)]
    [InlineData(double.NegativeInfinity, DockLayoutPlan.DefaultPanelSize)]
    [InlineData(-5, DockLayoutPlan.MinPanelSize)]
    [InlineData(159.9, DockLayoutPlan.MinPanelSize)]
    [InlineData(160, 160)]
    [InlineData(500, 500)]
    [InlineData(1200, 1200)]
    [InlineData(1200.1, DockLayoutPlan.MaxPanelSize)]
    public void U_DK_02_パネルの大きさを範囲に収める(double size, double expected) =>
        Assert.Equal(expected, DockLayoutPlan.ClampSize(size));

    [Fact]
    public void U_DK_03_モード画面かパネルかを答える_nullと知らないIDはどちらでもない()
    {
        DockLayoutPlan plan = Plan();
        Assert.True(plan.IsDocument("player"));
        Assert.False(plan.IsDocument("browser"));
        Assert.False(plan.IsDocument(null));
        Assert.False(plan.IsDocument("none"));
        Assert.True(plan.IsPanel("browser"));
        Assert.False(plan.IsPanel("player"));
        Assert.False(plan.IsPanel(null));
        Assert.Equal(DockPanelSide.Bottom, plan.FindPanel("mixer")!.Side);
        Assert.Null(plan.FindPanel("player"));
        Assert.Null(plan.FindPanel(null));
    }

    // 判定「空でない && 版が同じ」の複数条件網羅（空でない：真/偽 × 版：同じ/違う）
    [Theory]
    [InlineData("<Layout/>", DockLayoutPlan.CurrentVersion, true)]
    [InlineData("<Layout/>", DockLayoutPlan.CurrentVersion + 1, false)]
    [InlineData("<Layout/>", 0, false)]
    [InlineData(null, DockLayoutPlan.CurrentVersion, false)]
    [InlineData("", DockLayoutPlan.CurrentVersion, false)]
    [InlineData("  ", DockLayoutPlan.CurrentVersion, false)]
    [InlineData(null, 0, false)]
    public void U_DK_04_保存した配置を使うか(string? saved, int version, bool expected) =>
        Assert.Equal(expected, DockLayoutPlan.ShouldRestore(saved, version));

    // Accept の判定「ID が空でない」「種類が合う（パネル/モード画面）」「初めての ID」の組み合わせ
    [Theory]
    [InlineData(null, false, false)]
    [InlineData("", true, false)]
    [InlineData("player", false, true)]    // モード画面の場所にモード画面
    [InlineData("player", true, false)]    // パネルの場所にモード画面
    [InlineData("browser", true, true)]    // パネルの場所にパネル
    [InlineData("browser", false, false)]  // モード画面の場所にパネル
    [InlineData("none", false, false)]     // 知らない ID
    [InlineData("none", true, false)]
    public void U_DK_05_読み込んだ中身を受け付けるか(string? id, bool isPanel, bool expected) =>
        Assert.Equal(expected, Plan().BeginRestore().Accept(id, isPanel));

    [Fact]
    public void U_DK_06_同じIDは2回目から受け付けない()
    {
        DockLayoutRestore restore = Plan().BeginRestore();
        Assert.True(restore.Accept("player", false));
        Assert.False(restore.Accept("player", false));
        Assert.True(restore.Accept("browser", true));
        Assert.False(restore.Accept("browser", true));
    }

    [Fact]
    public void U_DK_07_全部そろっていれば直すことはない()
    {
        DockLayoutRestore restore = Plan().BeginRestore();
        foreach (string id in new[] { "player", "seq" })
        {
            restore.Accept(id, false);
        }

        foreach (string id in new[] { "browser", "info", "mixer" })
        {
            restore.Accept(id, true);
        }

        DockLayoutRepair repair = restore.Finish();
        Assert.Empty(repair.MissingDocuments);
        Assert.Empty(repair.MissingPanels);
        Assert.False(repair.UseDefault);
        Assert.True(repair.IsComplete);
    }

    [Fact]
    public void U_DK_08_足りないモード画面とパネルを教える()
    {
        DockLayoutRestore restore = Plan().BeginRestore();
        restore.Accept("seq", false);
        restore.Accept("info", true);

        DockLayoutRepair repair = restore.Finish();
        Assert.Equal(new[] { "player" }, repair.MissingDocuments);
        Assert.Equal(new[] { "browser", "mixer" }, repair.MissingPanels.Select(p => p.Id));
        Assert.False(repair.UseDefault);
        Assert.False(repair.IsComplete);
    }

    [Fact]
    public void U_DK_09_モード画面が1つも読めなければ初期配置にする()
    {
        DockLayoutRestore restore = Plan().BeginRestore();
        restore.Accept("browser", true);
        DockLayoutRepair repair = restore.Finish();
        Assert.True(repair.UseDefault);
        Assert.False(repair.IsComplete);
    }

    [Fact]
    public void U_DK_10_モード画面のない計画では初期配置の判定をしない()
    {
        // シェルはモード画面のない計画を作らせないが、計画だけなら作れる（判定の左側が偽になる場合）
        DockLayoutPlan plan = DockLayoutPlan.Create(new IModeModule[] { new FakePanelMode("browser", 70) });
        DockLayoutRestore restore = plan.BeginRestore();
        DockLayoutRepair repair = restore.Finish();
        Assert.False(repair.UseDefault);
        Assert.Single(repair.MissingPanels);
    }

    // IsComplete「!初期配置 && 足りないモード画面なし && 足りないパネルなし」の条件網羅（各条件だけを偽にする）
    [Theory]
    [InlineData(false, 0, 0, true)]
    [InlineData(true, 0, 0, false)]
    [InlineData(false, 1, 0, false)]
    [InlineData(false, 0, 1, false)]
    public void U_DK_11_直すことがないかの判定(bool useDefault, int missingDocuments, int missingPanels, bool expected)
    {
        var repair = new DockLayoutRepair(
            Enumerable.Repeat("a", missingDocuments).ToList(),
            Enumerable.Repeat(new DockPanelPlacement("p", DockPanelSide.Left, 300), missingPanels).ToList(),
            useDefault);
        Assert.Equal(expected, repair.IsComplete);
    }
}
