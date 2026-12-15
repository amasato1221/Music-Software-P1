using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.Avalonia.Views;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;
using MusicSoftware.Sampler.ViewModels;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Sampler.Avalonia.Tests;

/// <summary>サンプラーの画面（Avalonia 版）と、モードの作成のテスト。番号はテスト仕様書 5章の表。</summary>
public sealed class SamplerViewTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly SamplerEngine _engine = new();
    private readonly KitRepository _kits;

    public SamplerViewTests()
    {
        _kits = new KitRepository(_dir.Path, _s.Logger);
        _decoder.Buffers["a.wav"] = TestSamples.Constant(4800, 0.5f);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private SamplerViewModel CreateViewModel() =>
        new(_engine, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, null!);

    private SamplerViewModel CreateWithSample(int pad = 0)
    {
        SamplerViewModel vm = CreateViewModel();
        vm.SelectedPadIndex = pad;
        _s.Dialogs.OpenResult.Add("a.wav");
        vm.LoadFileCommand.Execute(null);
        _s.Dialogs.OpenResult.Clear();
        return vm;
    }

    private static List<Border> Pads(SamplerView view) =>
        view.PadGrid.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("pad")).ToList();

    // ===== モードの作成（SP-A01〜SP-A04） =====

    [Fact]
    public void SPA01_作成_引数のnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SamplerModeViewFactory((ModeContext)null!));
        Assert.Throws<ArgumentNullException>(() => new SamplerModeViewFactory((IModeModule)null!));
    }

    [Fact]
    public void SPA02_作成_共通サービスからモードを作りサンプラーの画面を返す() => Ui.Run(() =>
    {
        var factory = new SamplerModeViewFactory(_s.CreateContext());
        using IModeModule module = factory.Module;
        Assert.Equal(SamplerMode.Id, module.Id);
        Control view = factory.CreateView();
        Assert.IsType<SamplerView>(view);
        Assert.Same(module.ViewModel, view.DataContext);
        Assert.True(DragDrop.GetAllowDrop(view)); // ほかのモードの一覧・Finder からのドロップを受け付ける（Issue #114）
    });

    [Fact]
    public void SPA02b_作成_知らせ先がなくてもPCのファイルのドロップは受け付ける() => Ui.Run(() =>
    {
        // ほかのモードからの受け取り口（Issue #114）はつながないが、PC のファイルを落として読み込む口（Issue #113）は画面が持つ
        using IModeModule module = new SamplerModeViewFactory(_s.CreateContext()).Module;
        Control view = new SamplerModeViewFactory(module).CreateView();
        Assert.True(DragDrop.GetAllowDrop(view));
    });

    [Fact]
    public void SPA03_作成_サンプラー以外の画面のロジックなら例外() => Ui.Run(() =>
    {
        var factory = new SamplerModeViewFactory(new PlaceholderModeModule("sampler", "サンプラー", "説明", 1));
        Assert.Throws<InvalidOperationException>(() => factory.CreateView());
    });

    [Fact]
    public void SPA04_画面_ViewModelのnullは例外_設計用の作成もできる() => Ui.Run(() =>
    {
        Assert.Throws<ArgumentNullException>(() => new SamplerView(null!));
        var design = new SamplerView();
        Assert.Null(design.DataContext);
        Assert.Equal(-1, design.MousePad);
    });

    // ===== 表示とバインディング（SP-A05〜SP-A10） =====

    [Fact]
    public void SPA05_表示_16個のパッドと編集欄が出て描ける() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample();
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        Assert.Equal(16, Pads(view).Count);
        Assert.Equal(vm.Peaks, view.Region.Peaks);
        Assert.Equal(vm.KeyboardLowestNote, view.PianoKeys.LowestNote);
        Assert.Equal(vm.Octave.ToString(), view.OctaveText.Text);
        w.Render();
    });

    // パッドの色の条件：音あり（HasSample）・選択中（IsSelected）・鳴っている（IsActive）
    [Fact]
    public void SPA06_表示_パッドの色は音あり_選択中_鳴っている間で変わる() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample(0);
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        List<Border> pads = Pads(view);

        // パッド1：音あり・選択中、パッド2：音なし・選択外
        Assert.Equal(TrackColorConverter.BrushFor(0, TrackColorShade.Body), pads[0].Background);
        Assert.Equal(ThemeBrushes.Accent, pads[0].BorderBrush);
        Assert.Equal(ThemeBrushes.SurfaceRaised, pads[1].Background);
        Assert.Equal(ThemeBrushes.Border, pads[1].BorderBrush);

        // 鳴っている間は明るい色
        vm.PressPad(0);
        TestWindow.Flush();
        Assert.Equal(TrackColorConverter.BrushFor(0, TrackColorShade.Base), pads[0].Background);
        vm.ReleasePad(0);
        TestWindow.Flush();
        Assert.Equal(TrackColorConverter.BrushFor(0, TrackColorShade.Body), pads[0].Background);
        w.Render();
    });

    [Fact]
    public void SPA07_表示_未保存の印とキット名() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateViewModel();
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        Assert.False(view.DirtyMark.IsVisible);
        view.KitNameBox.Text = "テストキット";
        TestWindow.Flush();
        Assert.Equal("テストキット", vm.KitName);

        // 音を読み込むと未保存になる
        _s.Dialogs.OpenResult.Add("a.wav");
        w.Click(view.LoadFileButton);
        Assert.True(vm.IsDirty);
        Assert.True(view.DirtyMark.IsVisible);

        // 保存すると消える
        w.Click(view.SaveKitButton);
        Assert.False(vm.IsDirty);
        Assert.False(view.DirtyMark.IsVisible);
        Assert.Contains("テストキット", vm.KitNames);
    });

    [Fact]
    public void SPA08_操作_スライダーとチェックの変更がViewModelへ入る() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample();
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        view.VolumeSlider.Value = 0.4;
        view.RootNoteSlider.Value = 72;
        view.AttackSlider.Value = 100;
        view.ReleaseSlider.Value = 300;
        view.LoopCheck.IsChecked = true;
        view.GateCheck.IsChecked = !vm.IsGate;
        TestWindow.Flush();
        Assert.Equal(0.4, vm.Volume, 3);
        Assert.Equal(72, vm.RootNote);
        Assert.Equal(100, vm.AttackMs, 3);
        Assert.Equal(300, vm.ReleaseMs, 3);
        Assert.True(vm.LoopEnabled);
        Assert.True(view.Region.LoopEnabled);
        Assert.Equal(view.GateCheck.IsChecked, vm.IsGate);
    });

    // 判定 IsRecording（録音ボタンの文字と色、録音時間の表示）
    [Fact]
    public void SPA09_操作_録音ボタンで録音と停止が切り替わり表示も変わる() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateViewModel();
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        Assert.True(view.RecordText.IsVisible);
        Assert.False(view.StopText.IsVisible);
        Assert.False(view.RecordingTimeText.IsVisible);
        Assert.DoesNotContain("recording", view.RecordButton.Classes);

        w.Click(view.RecordButton);
        Assert.True(vm.IsRecording);
        Assert.False(view.RecordText.IsVisible);
        Assert.True(view.StopText.IsVisible);
        Assert.True(view.RecordingTimeText.IsVisible);
        Assert.Contains("recording", view.RecordButton.Classes);
        Assert.Equal(ThemeBrushes.Record, view.RecordButton.Foreground);
        Assert.False(view.LoadFileButton.IsEffectivelyEnabled);
        w.Render();

        w.Click(view.RecordButton);
        Assert.False(vm.IsRecording);
        Assert.True(view.RecordText.IsVisible);
    });

    [Fact]
    public void SPA10_操作_オクターブのボタンと鍵盤() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample();
        vm.IsKeyboardStyle = true;
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        int before = vm.Octave;
        w.Click(view.OctaveUpButton);
        Assert.Equal(before + 1, vm.Octave);
        w.Click(view.OctaveDownButton);
        Assert.Equal(before, vm.Octave);

        var p = w.At(view.PianoKeys, 5, view.PianoKeys.Bounds.Height - 5);
        w.Down(p);
        Assert.Contains(vm.KeyboardLowestNote, vm.PressedNotes);
        w.Up(p);
        Assert.DoesNotContain(vm.KeyboardLowestNote, vm.PressedNotes);
    });

    // ===== パッドのマウス操作（SP-A11〜SP-A14） =====

    [Fact]
    public void SPA11_パッド_押すと鳴り離すと止まる() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample(0);
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        Border pad = Pads(view)[0];
        Point p = w.CenterOf(pad);
        w.Down(p);
        Assert.Equal(0, view.MousePad);
        Assert.True(vm.Pads[0].IsActive);
        w.Up(p);
        Assert.Equal(-1, view.MousePad);
        Assert.False(vm.Pads[0].IsActive);
        w.Up(p); // 押していないときに離しても何もしない
        Assert.Equal(-1, view.MousePad);
    });

    // 判定 sender が PadViewModel の部品 && 左ボタン（MCC はテスト仕様書の表）
    [Fact]
    public void SPA12_パッド_右ボタンでは鳴らさない() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample(0);
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        Point p = w.CenterOf(Pads(view)[0]);
        w.Down(p, MouseButton.Right);
        Assert.Equal(-1, view.MousePad);
        Assert.False(vm.Pads[0].IsActive);
        w.Up(p, MouseButton.Right);
    });

    [Fact]
    public void SPA13_パッド_押したまま外へ出ると止まる_画面を外しても止まる() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample(0);
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        Border pad = Pads(view)[0];
        w.Down(w.CenterOf(pad));
        Assert.Equal(0, view.MousePad);

        // 外へ出た・つかみが外れた（どちらかで止まる）
        pad.RaiseEvent(new PointerEventArgs(InputElement.PointerExitedEvent, pad, new Pointer(1, PointerType.Mouse, true), w.Window, default, 0, new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
        Assert.Equal(-1, view.MousePad);
        Assert.False(vm.Pads[0].IsActive);
        w.Up(w.CenterOf(pad));

        // 押したまま画面を外す
        w.Down(w.CenterOf(pad));
        Assert.Equal(0, view.MousePad);
        w.Window.Content = null;
        TestWindow.Flush();
        Assert.Equal(-1, view.MousePad);
        Assert.False(vm.Pads[0].IsActive);
    });

    [Fact]
    public void SPA14_パッド_つかみが外れると止まる_別のパッドを押すと前のパッドは止まる() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample(0);
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        List<Border> pads = Pads(view);
        w.Down(w.CenterOf(pads[0]));
        Assert.Equal(0, view.MousePad);
        var pointer = new Pointer(2, PointerType.Mouse, true);
        pads[0].RaiseEvent(new PointerCaptureLostEventArgs(pads[0], pointer));
        Assert.Equal(-1, view.MousePad);
        w.Up(w.CenterOf(pads[0]));

        // 押している最中に別のパッドの押下が来たら、前のパッドを止めてから鳴らす
        w.Down(w.CenterOf(pads[0]));
        var press = new PointerPressedEventArgs(pads[5], pointer, w.Window, w.CenterOf(pads[5]), 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None);
        pads[5].RaiseEvent(press);
        Assert.Equal(5, view.MousePad);
        Assert.False(vm.Pads[0].IsActive);
        Assert.True(press.Handled);
        w.Up(w.CenterOf(pads[5]));

        // 中身がパッドでない枠（作り直しの途中など）では何もしない
        pads[6].DataContext = null;
        var other = new PointerPressedEventArgs(pads[6], pointer, w.Window, w.CenterOf(pads[6]), 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None);
        pads[6].RaiseEvent(other);
        Assert.Equal(-1, view.MousePad);
        Assert.False(other.Handled);
    });

    // ===== 鳴らし方の切り替え（SP-A15〜SP-A16） =====

    [Fact]
    public void SPA15_鳴らし方_ラジオボタンでViewModelが変わる() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateViewModel();
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        Assert.False(vm.IsKeyboardStyle);
        Assert.True(view.PadStyleRadio.IsChecked);
        Assert.False(view.KeyboardStyleRadio.IsChecked);

        w.Click(view.KeyboardStyleRadio);
        Assert.True(vm.IsKeyboardStyle);
        Assert.False(view.PadStyleRadio.IsChecked);

        w.Click(view.PadStyleRadio);
        Assert.False(vm.IsKeyboardStyle);
        Assert.False(view.KeyboardStyleRadio.IsChecked);
    });

    // 条件 表示中か × ViewModel の変化した項目（IsKeyboardStyle かそれ以外か）
    [Fact]
    public void SPA16_鳴らし方_ViewModelの変化は表示中だけラジオボタンに写す() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateViewModel();
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        vm.IsKeyboardStyle = true;
        TestWindow.Flush();
        Assert.True(view.KeyboardStyleRadio.IsChecked);
        Assert.False(view.PadStyleRadio.IsChecked);

        vm.Volume = 0.3; // ほかの項目の変化では何もしない
        TestWindow.Flush();
        Assert.True(view.KeyboardStyleRadio.IsChecked);

        // 外している間は写さず、表示し直したときに合わせる
        w.Window.Content = null;
        TestWindow.Flush();
        vm.IsKeyboardStyle = false;
        Assert.True(view.KeyboardStyleRadio.IsChecked);
        w.Window.Content = view;
        TestWindow.Flush();
        Assert.False(view.KeyboardStyleRadio.IsChecked);
        Assert.True(view.PadStyleRadio.IsChecked);
    });

    // ===== Issue #188：パッドの入れ替え・コピー、パッドごとの調整（SP-A24〜SP-A28） =====

    [Fact]
    public void SPA24_操作_パン_音程_微調整_逆再生_組の変更がViewModelへ入る() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample();
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        view.PanSlider.Value = -0.5;
        view.TuneSlider.Value = 5;
        view.FineTuneSlider.Value = -20;
        view.ReverseCheck.IsChecked = true;
        view.ChokeGroupBox.SelectedIndex = 2;
        TestWindow.Flush();
        Assert.Equal(-0.5, vm.Pan, 3);
        Assert.Equal("L50", view.PanText.Text);
        Assert.Equal(5, vm.Tune);
        Assert.Equal(-20, vm.FineTune);
        Assert.True(vm.IsReverse);
        Assert.Equal(2, vm.ChokeGroup);
        Assert.Equal(9, view.ChokeGroupBox.ItemCount);

        // パンはダブルクリックで中央に戻す
        var tap = new TappedEventArgs(InputElement.DoubleTappedEvent, new PointerEventArgs(InputElement.PointerPressedEvent, view.PanSlider,
            new Pointer(3, PointerType.Mouse, true), w.Window, default, 0, new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other), KeyModifiers.None));
        view.PanSlider.RaiseEvent(tap);
        Assert.True(tap.Handled);
        Assert.Equal(0, vm.Pan);
    });

    // 判定 押し始めたパッドがある && 離した位置にパッドがある && 別のパッド。MCC はテスト仕様書の表
    [Fact]
    public void SPA25_ドラッグ_別のパッドで離すと入れ替え_Ctrlなら写す() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample(0);
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        List<Border> pads = Pads(view);

        // (真,真,真) 入れ替え（空のパッドへは移動になる）
        w.Down(w.CenterOf(pads[0]));
        w.Move(w.CenterOf(pads[5]));
        w.Up(w.CenterOf(pads[5]));
        Assert.False(vm.Pads[0].HasSample);
        Assert.True(vm.Pads[5].HasSample);
        Assert.Equal(5, vm.SelectedPadIndex);
        Assert.Equal(-1, view.MousePad);

        // Ctrl を押して離すと写す
        w.Down(w.CenterOf(pads[5]));
        global::Avalonia.Headless.HeadlessWindowExtensions.MouseUp(w.Window, w.CenterOf(pads[2]), MouseButton.Left, RawInputModifiers.Control);
        TestWindow.Flush();
        Assert.True(vm.Pads[5].HasSample);
        Assert.True(vm.Pads[2].HasSample);
    });

    [Fact]
    public void SPA26_ドラッグ_同じパッド_パッドの外_押していないときは何もしない() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample(0);
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        List<Border> pads = Pads(view);
        Point center = w.CenterOf(pads[0]);

        // (真,真,偽) 同じパッドで離す（ふつうに鳴らしただけ）
        w.Down(center);
        w.Up(w.At(pads[0], 2, 2));
        Assert.True(vm.Pads[0].HasSample);
        Assert.Equal(0, vm.SelectedPadIndex);

        // (真,偽,－) パッドの外で離す
        w.Down(center);
        w.Up(w.CenterOf(view.Region));
        Assert.True(vm.Pads[0].HasSample);

        // (偽,－,－) 押していないのに離した
        w.Up(w.CenterOf(pads[3]));
        Assert.False(vm.Pads[3].HasSample);

        // 位置からパッドを探す（なければ -1）
        Assert.Equal(-1, view.PadAt(new Point(-50, -50)));
        Assert.Equal(3, view.PadAt(w.CenterOf(pads[3])));
    });

    [Fact]
    public void SPA27_ドラッグ_DropPadはViewModelへ渡す() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample(0);
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        Assert.True(view.DropPad(0, 4, copy: true));
        Assert.True(vm.Pads[0].HasSample);
        Assert.True(vm.Pads[4].HasSample);
        Assert.False(view.DropPad(9, 10, copy: false));   // どちらも空
    });

    [Fact]
    public void SPA28_右クリック_メニューを開いて選ぶとViewModelの操作になる() => Ui.Run(() =>
    {
        SamplerViewModel vm = CreateWithSample(0);
        var view = new SamplerView(vm);
        using var w = new TestWindow(view);
        List<Border> pads = Pads(view);

        IReadOnlyList<MenuItem> items = view.BuildMenuItems(0);
        Assert.Equal(new object[] { "コピー", "ここに貼り付け", "選択中のパッド（1）と入れ替え" }, items.Select(i => i.Header!));
        Assert.Equal(new[] { true, false, false }, items.Select(i => i.IsEnabled));
        items[0].RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.True(vm.HasCopiedPad);

        // パッドの枠で右クリックメニューを求めると開く
        var request = new ContextRequestedEventArgs();
        pads[7].RaiseEvent(request);
        Assert.True(request.Handled);
        Assert.NotNull(pads[7].ContextMenu);
        pads[7].ContextMenu!.Close();
        view.BuildMenuItems(7)[1].RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.True(vm.Pads[7].HasSample);

        // 中身がパッドでない枠では何もしない
        pads[8].DataContext = null;
        var other = new ContextRequestedEventArgs();
        pads[8].RaiseEvent(other);
        Assert.False(other.Handled);
    });
}
