using System.Globalization;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Recorder.Avalonia;
using MusicSoftware.Recorder.Avalonia.Controls;
using MusicSoftware.Recorder.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.Recorder.Avalonia.Tests;

/// <summary>録音・エフェクト画面（RecorderView）・変換・モードの作成のテスト。</summary>
public sealed class RecorderViewTests : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private RecorderViewModel CreateViewModel() => new(_env.Context, _env.Platform);

    /// <summary>名前のついた部品を探す。</summary>
    private static T Find<T>(Control root, string name)
        where T : Control =>
        root.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);

    // ───── 変換 ─────

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(null, true)]
    public void 変換_入れ替え_行きと戻り(bool? value, bool expected)
    {
        var converter = RecorderConverters.Inverse;
        Assert.Equal(expected, converter.Convert(value, typeof(bool), null, CultureInfo.InvariantCulture));
        Assert.Equal(expected, converter.ConvertBack(value, typeof(bool), null, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(3, false)]
    public void 変換_数が0か(int count, bool expected) =>
        Assert.Equal(expected, RecorderConverters.IsZero.Convert(count, typeof(bool), null, CultureInfo.InvariantCulture));

    // ───── モードの作成 ─────

    [Fact]
    public void 作成_録音の画面を作る() => Ui.Run(() =>
    {
        var factory = new RecorderModeViewFactory(_env.Context);
        using IModeModule module = factory.Module;
        Control view = factory.CreateView();
        Assert.IsType<RecorderView>(view);
        Assert.Same(module.ViewModel, view.DataContext);
    });

    [Fact]
    public void 作成_準備中のモードなら準備中の画面() => Ui.Run(() =>
    {
        using var module = new PlaceholderModeModule("recorder", "録音", "説明", 1);
        var factory = new RecorderModeViewFactory(module);
        Assert.IsType<PlaceholderView>(factory.CreateView());
    });

    [Fact]
    public void 作成_知らない画面なら例外()
    {
        var factory = new RecorderModeViewFactory(new OtherModule());
        Assert.Throws<InvalidOperationException>(() => factory.CreateView());
        Assert.Throws<ArgumentNullException>(() => new RecorderModeViewFactory((IModeModule)null!));
    }

    // ───── 「送る ▾」（Issue #114） ─────

    [Fact]
    public void 送るメニュー_押すと自分以外の送り先が並ぶ_選ぶと送る() => Ui.Run(() =>
    {
        RecorderViewModel vm = CreateViewModel();
        var view = new RecorderView { DataContext = vm };
        using var window = new TestWindow(view, 1200, 800);
        ContextMenu menu = view.OpenSendMenu()!;
        TestWindow.Flush();
        Assert.True(menu.IsOpen);
        var items = ((IEnumerable<MenuItem>)menu.ItemsSource!).ToArray();
        Assert.Equal(new object[] { "プレイヤーで再生", "サンプラーのパッドへ" }, items.Select(i => i.Header!));
        Assert.False(items[0].Command!.CanExecute(null)); // 録音を選んでいない
        menu.Close();

        view.DataContext = null;
        Assert.Null(view.OpenSendMenu());
    });

    // ───── 画面 ─────

    [Fact]
    public void 画面_通常録音とテイク録音の切り替え() => Ui.Run(() =>
    {
        RecorderViewModel vm = CreateViewModel();
        var view = new RecorderView { DataContext = vm };
        using var window = new TestWindow(view, 1200, 800);
        window.Render();

        // 通常録音：エフェクトチェーン・録音一覧が見え、テイク録音は隠れる
        Assert.True(Find<GroupBox>(view, "EffectChainGroup").IsVisible);
        Assert.True(Find<GroupBox>(view, "RecordingsGroup").IsVisible);
        Assert.False(Find<TakeCompView>(view, "TakeCompPanel").IsVisible);
        Assert.True(Find<RadioButton>(view, "NormalModeRadio").IsChecked);
        Assert.False(Find<RadioButton>(view, "TakeModeRadio").IsChecked);

        // テイク録音のボタンを押す → 入れ替わる
        Find<RadioButton>(view, "TakeModeRadio").IsChecked = true;
        TestWindow.Flush();
        Assert.True(vm.IsTakeMode);
        Assert.False(Find<GroupBox>(view, "EffectChainGroup").IsVisible);
        Assert.False(Find<GroupBox>(view, "RecordingsGroup").IsVisible);
        Assert.True(Find<TakeCompView>(view, "TakeCompPanel").IsVisible);
        Assert.Same(vm.TakeComp, Find<TakeCompView>(view, "TakeCompPanel").DataContext);
        window.Render();

        // 通常録音のボタンで戻す（入れ替えの変換の戻り）
        Find<RadioButton>(view, "NormalModeRadio").IsChecked = true;
        TestWindow.Flush();
        Assert.False(vm.IsTakeMode);
        Assert.True(Find<GroupBox>(view, "EffectChainGroup").IsVisible);
    });

    [Fact]
    public void 画面_VST3が使えないとき_欄を灰色で出し理由を添える() => Ui.Run(() =>
    {
        // Mac と同じ：VST3 が使えない。欄は消さずに押せない表示にし、注記とツールチップで理由を出す（Issue #124）
        _env.Vst3Host = UnsupportedVst3Host.Instance;
        var view = new RecorderView { DataContext = CreateViewModel() };
        using var window = new TestWindow(view, 1200, 800);
        WrapPanel row = Find<WrapPanel>(view, "Vst3Row");
        Assert.True(row.IsVisible);
        Assert.False(row.IsEnabled);
        Assert.Equal(PlatformLimitNotice.Vst3, ToolTip.GetTip(row));
        Assert.True(ToolTip.GetShowOnDisabled(row));
        Assert.True(Find<TextBlock>(view, "Vst3Note").IsVisible);
    });

    [Fact]
    public void 画面_VST3が使えるとき_欄とプラグイン画面のボタンを出す() => Ui.Run(() =>
    {
        var host = new FakeVst3Host();
        host.Installed.Add(new Vst3PluginInfo("/vst3/A.vst3", "A"));
        _env.Vst3Host = host;
        RecorderViewModel vm = CreateViewModel();
        vm.Activate(); // 画面に出たときにプラグインを探す
        var view = new RecorderView { DataContext = vm };
        using var window = new TestWindow(view, 1200, 800);
        WrapPanel row = Find<WrapPanel>(view, "Vst3Row");
        Assert.True(row.IsVisible);
        Assert.True(row.IsEnabled);
        Assert.Null(ToolTip.GetTip(row));
        Assert.False(Find<TextBlock>(view, "Vst3Note").IsVisible);

        vm.SelectedVst3Plugin = vm.Vst3Plugins.Single();
        vm.AddVst3Command.Execute(null);
        TestWindow.Flush();
        window.Render();

        // プラグインのエフェクトだけ「プラグイン画面」のボタンが見える
        List<Button> pluginButtons = view.GetVisualDescendants().OfType<Button>().Where(b => (b.Content as string) == "プラグイン画面").ToList();
        Assert.Equal(vm.Effects.Count, pluginButtons.Count);
        Assert.Single(pluginButtons, b => b.IsVisible);
        Assert.Contains(vm.Effects, e => e.IsPlugin);
        Assert.Contains(vm.Effects, e => !e.IsPlugin);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 画面_MP3に変換のボタン_使えるときだけ押せる(bool available) => Ui.Run(() =>
    {
        _env.Mp3.IsAvailable = available;
        RecorderViewModel vm = CreateViewModel();
        var view = new RecorderView { DataContext = vm };
        using var window = new TestWindow(view, 1200, 800);
        Assert.Equal(available, vm.IsMp3Available);
        Button button = Find<Button>(view, "Mp3Button");
        Assert.Equal(available, button.IsEnabled);

        // 使えないときだけ理由のツールチップを出す（押せない状態でも出す）（Issue #124）
        Assert.Equal(available ? null : PlatformLimitNotice.Mp3Convert, ToolTip.GetTip(button));
        Assert.True(ToolTip.GetShowOnDisabled(button));
    });

    [Fact]
    public void 画面_エフェクトのOFFとペダルボード() => Ui.Run(() =>
    {
        RecorderViewModel vm = CreateViewModel();
        vm.SelectedEffectType = vm.EffectTypes.Single(t => t.Name == "ペダルボード");
        vm.AddEffectCommand.Execute(null);
        EffectViewModel board = vm.Effects.Single(e => e.IsPedalboard);
        var view = new RecorderView { DataContext = vm };
        using var window = new TestWindow(view, 1200, 900);
        window.Render();

        // ペダルなしの系統は「ペダルなし」を出す
        List<TextBlock> noPedal() => view.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Text == "（ペダルなし：そのまま通します）").ToList();
        Assert.Equal(board.Branches.Count, noPedal().Count);
        Assert.All(noPedal(), t => Assert.True(t.IsVisible));

        // ペダルを足すと、その系統の「ペダルなし」が消え、ペダルのつまみが出る
        PedalBranchViewModel branch = board.Branches[0];
        branch.SelectedPedalType = branch.PedalTypes[0];
        branch.AddPedalCommand.Execute(null);
        TestWindow.Flush();
        window.Render();
        Assert.Single(branch.Pedals);
        Assert.Equal(board.Branches.Count - 1, noPedal().Count(t => t.IsVisible));

        // エフェクトを OFF にすると、つまみは押せなくなり、「OFF：音に効きません」が出る
        board.Enabled = false;
        TestWindow.Flush();
        window.Render();
        List<ItemsControl> knobs = view.GetVisualDescendants().OfType<ItemsControl>().Where(i => i.Classes.Contains("knobs")).ToList();
        Assert.Contains(knobs, k => !k.IsEffectivelyEnabled);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "（OFF：音に効きません）" && t.IsVisible);
        Assert.NotEmpty(view.GetVisualDescendants().OfType<KnobControl>());
    });

    [Fact]
    public void 画面_エフェクトの上下と削除のボタン() => Ui.Run(() =>
    {
        RecorderViewModel vm = CreateViewModel();
        vm.SelectedEffectType = vm.EffectTypes[0];
        vm.AddEffectCommand.Execute(null);
        vm.AddEffectCommand.Execute(null);
        int count = vm.Effects.Count;
        EffectViewModel last = vm.Effects[^1];
        var view = new RecorderView { DataContext = vm };
        using var window = new TestWindow(view, 1200, 900);
        window.Render();

        // 最後のエフェクトの「↑」で1つ上がる（ボタンの命令は画面全体の ViewModel のもの）
        Button up = view.GetVisualDescendants().OfType<Button>().Where(b => (b.Content as string) == "↑" && b.CommandParameter == last).Single();
        Assert.Same(vm.MoveEffectUpCommand, up.Command);
        up.Command!.Execute(up.CommandParameter);
        Assert.Same(last.Effect, vm.Effects[^2].Effect); // 並べ替えると ViewModel は作り直される
        last = vm.Effects[^2];
        window.Render();

        Button remove = view.GetVisualDescendants().OfType<Button>().Where(b => (b.Content as string) == "×" && b.CommandParameter == last).Single();
        Assert.Same(vm.RemoveEffectCommand, remove.Command);
        Button down = view.GetVisualDescendants().OfType<Button>().Where(b => (b.Content as string) == "↓" && b.CommandParameter == last).Single();
        Assert.Same(vm.MoveEffectDownCommand, down.Command);
        Assert.Equal(count, vm.Effects.Count);
    });

    [Fact]
    public void 画面_録音一覧と処理中の覆い() => Ui.Run(() =>
    {
        Directory.CreateDirectory(_env.RecordingFolder);
        TestAudio.WriteWav(Path.Combine(_env.RecordingFolder, "a.wav"), TestAudio.Sine(440, 48000, 4800, 2), 48000, 2);
        RecorderViewModel vm = CreateViewModel();
        vm.RefreshRecordingsCommand.Execute(null);
        var view = new RecorderView { DataContext = vm };
        using var window = new TestWindow(view, 1200, 800);
        window.Render();

        ListBox list = Find<ListBox>(view, "RecordingList");
        Assert.Single(vm.Recordings);
        Assert.Equal(1, list.ItemCount);
        list.SelectedIndex = 0;
        TestWindow.Flush();
        Assert.Same(vm.Recordings[0], vm.SelectedRecording);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "a.wav");

        // 処理中でなければ覆いは出ない
        Assert.False(vm.IsProcessing);
        Assert.False(Find<Grid>(view, "ProcessingOverlay").IsVisible);
    });

    /// <summary>画面の種類が分からないモード（例外の確認用）。</summary>
    private sealed class OtherModule : IModeModule
    {
        public string Id => "other";
        public string DisplayName => "other";
        public string Description => "";
        public int Order => 0;
        public bool IsAvailable => true;
        public object ViewModel { get; } = new object();
        public void OnActivated() { }
        public void OnDeactivated() { }
        public bool HandleKey(KeyInput key) => false;
        public Task<bool> CanCloseAsync() => Task.FromResult(true);
        public void SaveState() { }
        public void Dispose() { }
    }
}
