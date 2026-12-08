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
        Assert.Equal(60, module.Order);
        Assert.True(module.IsAvailable);
        Assert.False(module.HandleKey(new KeyInput("Space", true, false, false, false, false)));
        Assert.True(await module.CanCloseAsync());
        Assert.Equal("プレイヤーで再生", Assert.Single(router.GetActions(AssetKind.Loop)).Label);

        var vm = Assert.IsType<BrowserViewModel>(module.ViewModel);
        Assert.Equal("前回", vm.SearchText);
        module.OnActivated();
        module.OnDeactivated();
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
        Assert.Equal(4, BrowserMode.DefaultFolders().Count);
        Assert.EndsWith("browser", BrowserMode.LibraryDirectory, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => BrowserMode.Create(null!, router));
        Assert.Throws<ArgumentNullException>(() => BrowserMode.Create(fakes.CreateContext(), null!));
        Assert.Throws<ArgumentNullException>(() => new BrowserModeModule(null!, null!));
        Assert.Throws<ArgumentNullException>(() => new BrowserModeModule(fakes.CreateContext(), null!));
    }
}
