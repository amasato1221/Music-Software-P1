using MusicSoftware.Browser.Tests.Fakes;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Browser.Tests;

/// <summary>モードの入口と本体（BrowserMode / BrowserModeModule）。</summary>
public class BrowserModeTests
{
    [Fact]
    public async Task Create_RegistersPlaylistTargetAndBehavesAsMode()
    {
        using var dir = new TempDir();
        var fakes = new FakeServices();
        var router = new AssetLoadRouter(fakes.Navigator);
        fakes.Settings.Values[BrowserMode.Id] = new BrowserSettings { SearchText = "前回" };

        IModeModule module = BrowserMode.Create(fakes.CreateContext(), router, new BrowserPlatform
        {
            BuiltInFolders = Array.Empty<Catalog.AssetFolder>(),
            LibraryDirectory = dir.Path,
            InfoReader = new FakeInfoReader(),
            FileOpener = new FakeOpener(),
        });

        Assert.Equal("browser", module.Id);
        Assert.Equal("素材ブラウザ", module.DisplayName);
        Assert.Equal(BrowserMode.Description, module.Description);
        Assert.Equal(70, module.Order);
        Assert.True(module.IsAvailable);
        Assert.False(module.HandleKey(new KeyInput("Space", true, false, false, false, false)));
        Assert.True(await module.CanCloseAsync());
        Assert.Equal("プレイヤーで再生", Assert.Single(router.GetActions(AssetKind.Loop)).Label);

        var vm = Assert.IsType<BrowserViewModel>(module.ViewModel);
        Assert.Equal("前回", vm.SearchText);
        module.OnActivated();
        module.OnDeactivated();

        // 試聴は短い音なので「再生中」には出さない。すべての音を止めるでは試聴を止める（鳴っていなくても失敗しない）
        var source = Assert.IsAssignableFrom<ISoundSourceMode>(module);
        source.SoundingChanged += (_, _) => throw new InvalidOperationException("知らせは来ない");
        source.SoundingChanged -= (_, _) => { };
        Assert.False(source.IsSounding);
        source.StopSound();
        vm.SearchText = "次回";
        module.SaveState();
        Assert.Equal("次回", ((BrowserSettings)fakes.Settings.Values[BrowserMode.Id]).SearchText);

        module.Dispose();
        module.Dispose();
    }

    [Fact]
    public void Create_DefaultPlatformAndValidation()
    {
        var fakes = new FakeServices();
        var router = new AssetLoadRouter(fakes.Navigator);
        using IModeModule module = BrowserMode.Create(fakes.CreateContext(), router);
        Assert.Equal(4 + BrowserMode.BuiltInLoopGroups.Count, BrowserMode.DefaultFolders().Count);
        Assert.EndsWith("browser", BrowserMode.LibraryDirectory, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => BrowserMode.Create(null!, router));
        Assert.Throws<ArgumentNullException>(() => BrowserMode.Create(fakes.CreateContext(), null!));
        Assert.Throws<ArgumentNullException>(() => new BrowserModeModule(null!, null!));
        Assert.Throws<ArgumentNullException>(() => new BrowserModeModule(fakes.CreateContext(), null!));
    }
}

/// <summary>素材ブラウザをパネルとして置くときの決まり（BR-DK-xx。詳細設計書 2.13）。</summary>
public class BrowserPanelTests
{
    [Fact]
    public void BR_DK_01_左に置くパネルとして作られる()
    {
        var fakes = new FakeServices();
        using IModeModule module = BrowserMode.Create(fakes.CreateContext(), new AssetLoadRouter(fakes.Navigator));
        var panel = Assert.IsAssignableFrom<IDockPanelMode>(module);
        Assert.Equal(DockPanelSide.Left, panel.DefaultSide);
        Assert.Equal(BrowserModeModule.PanelWidth, panel.DefaultSize);
    }

    // 判定「NaN でない && ∞ でない && 0 より大きい && 細い表示の幅より狭い」の条件網羅（各条件だけを偽にする）
    [Theory]
    [InlineData(300, true)]
    [InlineData(559.9, true)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(560, false)]
    [InlineData(1200, false)]
    public void BR_DK_02_細い表示にするか(double width, bool expected) =>
        Assert.Equal(expected, BrowserPanelLayout.IsCompact(width));

    [Fact]
    public void BR_DK_03_細い表示では列を減らし入力欄を細くする()
    {
        Assert.Equal(new[] { "★", "名前", "タグ" }, BrowserPanelLayout.Columns(true));
        Assert.Equal(7, BrowserPanelLayout.Columns(false).Count);
        Assert.All(BrowserPanelLayout.CompactColumns, c => Assert.Contains(c, BrowserPanelLayout.AllColumns));
        Assert.True(BrowserPanelLayout.SearchBoxWidth(true) < BrowserPanelLayout.SearchBoxWidth(false));
        Assert.True(BrowserPanelLayout.TagBoxWidth(true) < BrowserPanelLayout.TagBoxWidth(false));

        // 細い表示の入力欄は、パネルの最小幅（Core の MinPanelSize）から余白を除いた幅に収まる
        Assert.True(BrowserPanelLayout.TagBoxWidth(true) <= Core.Layout.DockLayoutPlan.MinPanelSize + 16);
    }
}
