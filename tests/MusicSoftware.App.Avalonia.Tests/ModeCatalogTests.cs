using MusicSoftware.App.Avalonia;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Browser.Avalonia;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Avalonia;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.App.Avalonia.Tests;

public class ModeCatalogTests
{
    [Fact]
    public void 画面のあるモードはその画面で_ほかは準備中で作る()
    {
        var rig = new TestRig();
        using AppHost host = AppHost.Start(rig.Options());
        IReadOnlyList<IModeViewFactory> modes = host.Factories;
        Assert.Equal(new[] { "player", "synth", "sequencer", "recorder", "sampler", "audioedit", "browser" }, modes.Select(m => m.Module.Id));
        Assert.Equal(new[] { 10, 20, 30, 40, 50, 60, 70 }, modes.Select(m => m.Module.Order));
        // 画面ができたモードはその画面、まだのモードは「準備中」
        Assert.IsType<PlayerModeViewFactory>(modes[0]);
        Assert.IsType<MusicSoftware.Recorder.Avalonia.RecorderModeViewFactory>(modes.Single(m => m.Module.Id == "recorder"));
        Assert.IsType<MusicSoftware.Sequencer.Avalonia.SequencerModeViewFactory>(modes.Single(m => m.Module.Id == "sequencer"));
        Assert.IsType<MusicSoftware.AudioEdit.Avalonia.AudioEditModeViewFactory>(modes.Single(m => m.Module.Id == "audioedit"));
        Assert.IsType<BrowserModeViewFactory>(modes[6]);
        Assert.All(modes.Where(m => m is PlaceholderModeViewFactory or PreparingPanelViewFactory), m => Assert.Equal(ModeCatalog.PreparingMessage, m.Module.Description));
        Assert.True(host.Shell.IsPanel("browser"));
    }

    [Fact]
    public void パネルの準備中は指定の側と幅でパネルにし_準備中の画面を出す() => Ui.Run(() =>
    {
        var inner = new PlaceholderModeModule("p", "パネル", ModeCatalog.PreparingMessage, 80);
        var factory = new PreparingPanelViewFactory(inner, DockPanelSide.Right, 250);
        var panel = Assert.IsAssignableFrom<IDockPanelMode>(factory.Module);
        Assert.Equal("p", factory.Module.Id);
        Assert.Equal(DockPanelSide.Right, panel.DefaultSide);
        Assert.Equal(250, panel.DefaultSize);
        Assert.Equal(ModeCatalog.PreparingMessage, factory.Module.Description);
        factory.Module.OnActivated();
        factory.Module.OnDeactivated();
        Assert.Same(inner.ViewModel, factory.CreateView().DataContext);
    });

    [Fact]
    public void 作れないモードは失敗の準備中にしてほかは作る()
    {
        var logger = new ListLogger();
        var router = new AssetLoadRouter(new FakeNavigator());
        var ok = new PlaceholderModeViewFactory(new PlaceholderModeModule("a", "A", "説明", 1));
        IReadOnlyList<IModeViewFactory> result = ModeCatalog.Create(
            new[]
            {
                new ModeCreator("a", "A", 1, () => ok),
                new ModeCreator("b", "B", 2, () => throw new InvalidOperationException("失敗")),
            },
            router,
            logger);
        Assert.Same(ok, result[0]);
        Assert.Equal("b", result[1].Module.Id);
        Assert.Equal(2, result[1].Module.Order);
        Assert.Equal(ModeCatalog.FailedMessage, result[1].Module.Description);
        Assert.Contains("E モード「B」を作成できませんでした", logger.Lines);
    }

    [Fact]
    public void 材料なしでは作れない() =>
        Assert.Throws<ArgumentNullException>(() => ModeCatalog.CreateAll(null!, new ListLogger()));

    private sealed class FakeNavigator : IModeNavigator
    {
        public string CurrentModeId => string.Empty;

        public void SwitchTo(string modeId)
        {
        }
    }
}
