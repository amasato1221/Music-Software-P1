using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Controls.Primitives;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Modes;
using MusicSoftware.Tests.Fakes;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>シーケンサー画面（本体）とモードの作成のテスト。</summary>
public class SequencerViewTests
{
    [Fact]
    public void 横のスクロールバーの範囲()
    {
        // 幅 544px、0.1px/tick → 見える 5440 tick
        Assert.Equal(new ScrollRange(30720 - 5440, 5440, 4896, 340, 100), SequencerView.HorizontalRange(544, 0.1, 30720, 100));

        // 内容が見える範囲より短いときは最大 0
        Assert.Equal(0, SequencerView.HorizontalRange(544, 0.1, 1000, 0).Maximum);
    }

    [Fact]
    public void 縦のスクロールバーの範囲()
    {
        // 高さ 300px、段 12px → 25 段
        Assert.Equal(new ScrollRange(103, 25, 23, 1, 43), SequencerView.VerticalRange(300, 12, 84));

        // 段が 128 より多い・ページ送りは最低 1
        ScrollRange big = SequencerView.VerticalRange(12 * 200, 12, 127);
        Assert.Equal(0, big.Maximum);
        Assert.Equal(1, SequencerView.VerticalRange(24, 12, 127).LargeChange);
        Assert.Equal(84, SequencerView.TopNoteFromScroll(43.4));
    }

    [Fact]
    public void 画面を描きスクロールバーとピアノロールを合わせる() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        Assert.Same(vm, view.ViewModel);
        Assert.False(view.IsTimerRunning);
        using var w = new TestWindow(view, 1400, 900);
        Assert.True(view.IsTimerRunning);
        w.Render();

        ScrollBar h = view.FindControl<ScrollBar>("HorizontalBar")!;
        ScrollBar v = view.FindControl<ScrollBar>("VerticalBar")!;
        view.UpdateScrollBars();
        Assert.Equal(vm.PianoRoll.ScrollTick, h.Value);
        Assert.Equal(127 - vm.PianoRoll.TopNote, v.Value);

        // スクロールバーを動かすとピアノロールが動く
        h.Value = 960;
        Assert.Equal(960, vm.PianoRoll.ScrollTick);
        v.Value = 50;
        Assert.Equal(77, vm.PianoRoll.TopNote);

        // ピアノロールが動くとスクロールバーが合う
        vm.PianoRoll.ScrollTick = 1920;
        Assert.Equal(1920, h.Value);

        // 表示の切り替え（ステップ入力・ミキサー・楽譜）でも描ける
        vm.IsStepView = true;
        w.Render();
        vm.IsMixerView = true;
        w.Render();
        vm.IsPianoRollView = true;
        vm.Display = SequencerDisplay.Score;
        w.Render();
        Assert.True(view.FindControl<Panel>("ScoreArea")!.IsVisible);

        w.Window.Content = null;
        TestWindow.Flush();
        Assert.False(view.IsTimerRunning);
    });

    [Fact]
    public void 全画面では上の帯とトラック一覧を隠し戻すと幅も戻す() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        Grid grid = view.FindControl<Grid>("RollGrid")!;
        grid.ColumnDefinitions[0].Width = new GridLength(300);
        vm.IsAssistPanelOpen = true;
        w.Render();
        Assert.True(view.FindControl<Border>("AssistPanel")!.IsVisible);

        Assert.True(vm.ToggleFullScreen());
        w.Render();
        Assert.False(view.FindControl<Border>("MainToolbar")!.IsVisible);
        Assert.False(view.FindControl<WrapPanel>("ViewBar")!.IsEffectivelyVisible);
        Assert.False(view.FindControl<Border>("AssistPanel")!.IsVisible);
        Assert.False(view.FindControl<ToggleButton>("AssistPanelToggle")!.IsVisible);
        Assert.False(view.FindControl<DockPanel>("TrackPanel")!.IsVisible);
        Assert.False(view.FindControl<GridSplitter>("TrackSplitter")!.IsVisible);
        Assert.True(view.FindControl<Border>("FullScreenBar")!.IsVisible);
        Assert.Equal(0, grid.ColumnDefinitions[0].Width.Value);
        Assert.Equal(0, grid.ColumnDefinitions[0].MinWidth);
        Assert.Equal(0, grid.ColumnDefinitions[1].Width.Value);

        // 同じ状態をもう一度当てても変わらない（幅を覚え直さない）
        view.ApplyFullScreen(true);
        Assert.Equal(0, grid.ColumnDefinitions[0].Width.Value);

        vm.ExitFullScreen();
        w.Render();
        Assert.True(view.FindControl<Border>("MainToolbar")!.IsVisible);
        Assert.True(view.FindControl<DockPanel>("TrackPanel")!.IsVisible);
        Assert.True(view.FindControl<Border>("AssistPanel")!.IsVisible);
        Assert.False(view.FindControl<Border>("FullScreenBar")!.IsVisible);
        Assert.Equal(300, grid.ColumnDefinitions[0].Width.Value);
        Assert.Equal(SequencerView.TrackPanelMinWidth, grid.ColumnDefinitions[0].MinWidth);
        Assert.Equal(SequencerView.SplitterWidth, grid.ColumnDefinitions[1].Width.Value);
    });

    [Fact]
    public void 音声トラックではピアノロールの代わりに波形の欄を出す() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        PianoRollControl roll = view.FindControl<PianoRollControl>("Roll")!;
        AudioClipLaneControl lane = view.FindControl<AudioClipLaneControl>("AudioLane")!;
        Assert.False(lane.IsVisible);
        Assert.Equal(1, roll.Opacity);

        AudioTrackAddResult result = vm.AddAudioTracks(new[] { new AudioTrackSource("声", files.WriteWave("a.wav", 4800)) });
        Assert.Equal(1, result.Added);
        vm.SelectedTrack = vm.Tracks[^1];
        Assert.True(vm.IsAudioTrackSelected);
        Assert.True(lane.IsVisible);
        Assert.Equal(0, roll.Opacity);
        Assert.False(roll.IsHitTestVisible);
        w.Render();

        vm.SelectedTrack = vm.Tracks[0];
        Assert.False(lane.IsVisible);
        Assert.True(roll.IsHitTestVisible);
    });

    [Fact]
    public void オートメーションの行でレーンを加え消せる() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        WrapPanel bar = view.FindControl<WrapPanel>("AutomationBar")!;
        Assert.Same(vm.Automation, bar.DataContext);
        AutomationLanesControl lanes = view.FindControl<AutomationLanesControl>("Lanes")!;
        Assert.Equal(0, lanes.Bounds.Height);

        // パネルを出して「＋レーン」
        bar.Children.OfType<CheckBox>().First().IsChecked = true;
        Assert.True(vm.Automation.IsPanelVisible);
        Button add = bar.Children.OfType<Button>().First(b => b.GetType() == typeof(Button));
        add.Command!.Execute(add.CommandParameter);
        w.Render();
        Assert.Single(vm.Automation.Lanes);
        Assert.Equal(AutomationLanesControl.LaneHeight, lanes.Bounds.Height);

        // レーンの ✕ で消す（ボタンのコマンドは AutomationViewModel のもの）
        Button remove = bar.GetLogicalDescendants().OfType<Button>().First(b => (string?)b.Content == "✕");
        Assert.Same(vm.Automation.RemoveLaneCommand, remove.Command);
        remove.Command!.Execute(remove.CommandParameter);
        w.Render();
        Assert.Empty(vm.Automation.Lanes);

        // ミキサーの画面は Mixer を受け取る
        Assert.Same(vm.Mixer, view.FindControl<MixerView>("MixerArea")!.DataContext);
    });

    [Fact]
    public void タイマーで再生位置を進める() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);

        // 止まっている → 再生中 → 止めた直後
        view.OnTick();
        vm.TogglePlay();
        view.OnTick();
        vm.StopTransport();
        view.OnTick();
        Assert.False(vm.IsPlaying);

        // 再生が自分で止まった（最後まで再生した）直後のタイマー
        vm.TogglePlay();
        view.OnTick();
        Assert.True(vm.IsPlaying);
        vm.Player.Stop();
        view.OnTick();
        Assert.False(vm.IsPlaying);
    });

    [Fact]
    public void トラック設定はOKなら反映しキャンセルなら何もしない() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        TrackSettingsWindow? shown = null;
        view.ShowTrackSettings = d =>
        {
            shown = d;
            d.FindControl<TextBox>("NameBox")!.Text = "メロディ";
            return Task.FromResult(true);
        };
        Assert.True(view.OpenTrackSettingsAsync(vm.SelectedTrack).Result);
        Assert.NotNull(shown);
        Assert.Equal("メロディ", vm.Tracks[0].Name);

        view.ShowTrackSettings = d =>
        {
            d.FindControl<TextBox>("NameBox")!.Text = "使わない";
            return Task.FromResult(false);
        };
        Assert.False(view.OpenTrackSettingsAsync(vm.SelectedTrack).Result);
        Assert.Equal("メロディ", vm.Tracks[0].Name);

        // トラックがない
        Assert.False(view.OpenTrackSettingsAsync(null).Result);

        // トラック一覧のダブルクリックから開く（既定の処理はウィンドウがあれば出す）
        vm.SelectedTrack = vm.Tracks[0];
        int opened = 0;
        view.ShowTrackSettings = _ =>
        {
            opened++;
            return Task.FromResult(false);
        };
        ListBox list = view.FindControl<ListBox>("TrackList")!;
        list.RaiseEvent(new global::Avalonia.Input.TappedEventArgs(global::Avalonia.Input.InputElement.DoubleTappedEvent, null!));
        Assert.Equal(1, opened);
    });

    [Fact]
    public void 既定のトラック設定の出し方() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();

        // ウィンドウに置いていないときは出さない
        var loose = new SequencerView(vm);
        Assert.False(loose.ShowTrackSettings(new TrackSettingsWindow()).Result);

        // ウィンドウに置いたときは出す（すぐ閉じる）
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        var dialog = new TrackSettingsWindow();
        Task<bool> result = view.ShowTrackSettings(dialog);
        TestWindow.Flush();
        dialog.Close(true);
        TestWindow.Flush();
        Assert.True(result.Result);
    });

    [Fact]
    public void デザイナー用の作り方とnull() => Ui.Run(() =>
    {
        Assert.NotNull(new SequencerView());
        Assert.Throws<ArgumentNullException>(() => new SequencerView(null!));
    });

    [Fact]
    public void モードの作成で画面と部品を用意する() => Ui.Run(() =>
    {
        ModeContext context = new TestEnvironment().CreateContext();
        var factory = new SequencerModeViewFactory(context);
        var vm = Assert.IsType<SequencerViewModel>(factory.Module.ViewModel);
        Assert.IsType<PlatformMp3Encoder>(vm.Mp3Encoder);
        Control created = factory.CreateView();
        Assert.IsType<SequencerView>(created);
        Assert.True(global::Avalonia.Input.DragDrop.GetAllowDrop(created)); // ほかのモードからのドロップを受け付ける（Issue #114）

        var placeholder = new SequencerModeViewFactory(new PlaceholderModeModule("seq", "シーケンサー", "説明", 30), context);
        Assert.IsType<PlaceholderView>(placeholder.CreateView());

        var unknown = new SequencerModeViewFactory(new OtherModule(), context);
        Assert.Throws<InvalidOperationException>(() => unknown.CreateView());
        Assert.Throws<ArgumentNullException>(() => new SequencerModeViewFactory(null!, context));
        Assert.Throws<ArgumentNullException>(() => new SequencerModeViewFactory(new OtherModule(), null!));
    });

    private sealed class OtherModule : IModeModule
    {
        public string Id => "other";

        public string DisplayName => "other";

        public string Description => string.Empty;

        public int Order => 0;

        public bool IsAvailable => true;

        public object ViewModel { get; } = new object();

        public void OnActivated()
        {
        }

        public void OnDeactivated()
        {
        }

        public bool HandleKey(KeyInput key) => false;

        public Task<bool> CanCloseAsync() => Task.FromResult(true);

        public void SaveState()
        {
        }

        public void Dispose()
        {
        }
    }
}
