using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Avalonia;
using MusicSoftware.AudioEdit.Avalonia.Pitch;
using MusicSoftware.AudioEdit.Avalonia.Timing;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.Pitch;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.AudioEdit.Avalonia.Tests;

/// <summary>オーディオ編集の画面（AudioEditView・PitchEditView）とモードの作成のテスト。</summary>
public sealed class AudioEditViewTests
{
    private readonly FakeServices _s = new();

    private static T Find<T>(Control root, string name)
        where T : Control =>
        root.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);

    // ───── モードの作成 ─────

    [Fact]
    public void 作成_オーディオ編集の画面を作る() => Ui.Run(() =>
    {
        var factory = new AudioEditModeViewFactory(_s.CreateContext());
        using IModeModule module = factory.Module;
        Control view = factory.CreateView();
        Assert.IsType<AudioEditView>(view);
        Assert.Same(module.ViewModel, view.DataContext);
        Assert.True(DragDrop.GetAllowDrop(view)); // ほかのモードの一覧・Finder からのドロップを受け付ける（Issue #114）
    });

    [Fact]
    public void 作成_知らせ先がなくてもPCのファイルのドロップは受け付ける() => Ui.Run(() =>
    {
        // ほかのモードからの受け取り口（Issue #114）はつながないが、PC のファイルを落として開く口（Issue #113）は画面が持つ
        using IModeModule module = AudioEditMode.Create(_s.CreateContext());
        Control view = new AudioEditModeViewFactory(module).CreateView();
        Assert.True(DragDrop.GetAllowDrop(view));
    });

    [Fact]
    public void 作成_知らない画面なら例外()
    {
        using var module = new PlaceholderModeModule("audioedit", "オーディオ編集", "説明", 1);
        var factory = new AudioEditModeViewFactory(module);
        Assert.Throws<InvalidOperationException>(() => factory.CreateView());
        Assert.Throws<ArgumentNullException>(() => new AudioEditModeViewFactory((IModeModule)null!));
    }

    [Fact]
    public void 画面_ViewModelがnullなら例外() => Ui.Run(() =>
        Assert.Throws<ArgumentNullException>(() => new AudioEditView(null!)));

    // ───── 画面 ─────

    [Fact]
    public void 画面_画面に置かれている間だけ再生位置を更新する() => Ui.Run(() =>
    {
        using var module = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), new FakeDecoder());
        var view = new AudioEditView(module.AudioEditViewModel);
        Assert.False(view.IsTimerRunning);
        using (var window = new TestWindow(view, 1100, 700))
        {
            Assert.True(view.IsTimerRunning);
            view.OnTick();

            // ViewModel がなければ何もしない
            view.DataContext = null;
            view.OnTick();
            window.Window.Content = null;
            Assert.False(view.IsTimerRunning);
        }
    });

    [Fact]
    public void 画面_ページの切り替え_タイミングと音程と切り貼りと準備中() => Ui.Run(() =>
    {
        var pages = new List<IAudioEditPage>(AudioEditMode.CreateDefaultPages(_s.Status))
        {
            new PlaceholderEditPage("ほか", "準備中のページです"),
        };
        using var module = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), new FakeDecoder(), pages);
        AudioEditViewModel vm = module.AudioEditViewModel;
        var view = new AudioEditView(vm);
        using var window = new TestWindow(view, 1100, 700);
        window.Render();

        // タブの名前はページの名前
        TabControl tabs = Find<TabControl>(view, "PageTabs");
        Assert.Equal(4, tabs.ItemCount);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "タイミング");
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "音程");

        // 最初はタイミングのページ（波形の編集部品と操作の説明）
        TimingEditorView timing = view.GetVisualDescendants().OfType<TimingEditorView>().Single();
        Assert.Same(vm.Pages[0], timing.Page);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == TimingEditorView.HelpText);

        // 音程のページ
        vm.SelectedPage = vm.Pages[1];
        TestWindow.Flush();
        window.Render();
        PitchEditView pitch = view.GetVisualDescendants().OfType<PitchEditView>().Single();
        Assert.Same(vm.Pages[1], pitch.DataContext);
        Assert.Same(vm.Pages[1], view.GetVisualDescendants().OfType<PitchRollView>().Single().Page);

        // 切り貼りのページ（波形の部品と操作の説明、Issue #170）
        vm.SelectedPage = vm.Pages[2];
        TestWindow.Flush();
        window.Render();
        Assert.Same(vm.Pages[2], view.GetVisualDescendants().OfType<MusicSoftware.AudioEdit.Avalonia.Cut.CutEditorView>().Single().Page);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == MusicSoftware.AudioEdit.Avalonia.Cut.CutEditorView.HelpText);

        // 準備中のページ
        tabs.SelectedIndex = 3;
        TestWindow.Flush();
        window.Render();
        Assert.Same(vm.Pages[3], vm.SelectedPage);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "準備中のページです");
    });

    [Fact]
    public async Task 画面_未保存の印と処理中の文字()
    {
        var decoder = new FakeDecoder();
        decoder.Clips["a.wav"] = TestClips.Constant(48000, 0.5f);
        var page = new FakePage { Title = "A" };
        using var module = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), decoder, new IAudioEditPage[] { page });
        AudioEditViewModel vm = module.AudioEditViewModel;
        await vm.OpenFileAsync("a.wav");

        Ui.Run(() =>
        {
            var view = new AudioEditView(vm);
            using var window = new TestWindow(view, 1100, 700);
            Assert.False(Find<TextBlock>(view, "DirtyMark").IsVisible);
            Assert.False(Find<TextBlock>(view, "BusyText").IsVisible);

            // ページに編集がある → 未保存の印が出る
            page.HasPendingEdits = true;
            TestWindow.Flush();
            Assert.True(vm.IsDirty);
            Assert.True(Find<TextBlock>(view, "DirtyMark").IsVisible);
            window.Render();
        });
    }

    // ───── 音程ページの画面 ─────

    [Fact]
    public async Task 音程_選んでいないと下の欄は押せず_上下キーで半音動かす()
    {
        var page = new PitchEditPage(work => Task.FromResult(work()));
        await page.LoadAsync(Tones.TwoNotes());

        Ui.Run(() =>
        {
            var view = new PitchEditView { DataContext = page };
            using var window = new TestWindow(view, 1000, 500);
            window.Render();
            Assert.False(Find<WrapPanel>(view, "SelectionPanel").IsEnabled);

            page.SelectedNote = page.Notes[0];
            TestWindow.Flush();
            Assert.True(Find<WrapPanel>(view, "SelectionPanel").IsEnabled);

            // ↑ キーで半音上げ、↓ キーで半音下げる（画面全体のキー割り当て）
            view.Focus();
            window.Window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            TestWindow.Flush();
            Assert.Equal(1, page.Notes[0].Shift);
            window.Window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            window.Window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            TestWindow.Flush();
            Assert.Equal(-1, page.Notes[0].Shift);
            window.Render();
        });
    }
}
