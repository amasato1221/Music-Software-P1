using Avalonia.Headless;
using Avalonia.Input;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Avalonia.Cut;
using MusicSoftware.AudioEdit.Cut;
using MusicSoftware.Core.Platform;

namespace MusicSoftware.AudioEdit.Avalonia.Tests;

/// <summary>切り貼りの波形（CutEditorView）のテスト（Issue #170）。</summary>
public sealed class CutEditorViewTests
{
    private const double Width = 800;

    private static CutPageViewModel Loaded()
    {
        var page = new CutPageViewModel(new FakeStatus());
        page.Load(Tones.TwoNotes());
        return page;
    }

    private static int FrameAt(CutPageViewModel page, double x) =>
        page.ViewStart + (int)Math.Round(x / Width * (page.ViewEnd - page.ViewStart));

    [Theory]
    [InlineData(OsKind.Windows, "Shift+ホイール")]
    [InlineData(OsKind.MacOS, "⇧ホイール")]
    public void 説明はOSに合わせる(OsKind os, string wheel)
    {
        Assert.Contains(wheel, CutEditorView.HelpTextFor(os), StringComparison.Ordinal);
        Assert.Equal(CutEditorView.HelpTextFor(OsInfo.Current), CutEditorView.HelpText);
    }

    [Fact]
    public void ページや音がないときは何もしない() => Ui.Run(() =>
    {
        var view = new CutEditorView();
        using var window = new TestWindow(view, Width, 200);
        window.Render();
        Assert.False(view.PressAt(10));
        view.DragTo(20, true); // ドラッグしていない → 何もしない
        Assert.False(view.WheelAt(10, 1, false));
        Assert.False(view.HandleKey(Key.Delete)); // ページがない

        view.Page = new CutPageViewModel(new FakeStatus()); // ページはあるが音がない
        window.Render();
        Assert.False(view.PressAt(10));
        Assert.Equal(-1, view.Anchor);
        Assert.False(view.WheelAt(10, 1, false));
        Assert.True(view.HandleKey(Key.Delete)); // 消すコマンドに渡す（範囲がないので何も起きない）
        Assert.False(view.Page.HasPendingEdits);
    });

    [Fact]
    public void 押す_ドラッグ_範囲を選ぶ_ボタンを離していると選ばない() => Ui.Run(() =>
    {
        CutPageViewModel page = Loaded();
        var view = new CutEditorView { Page = page };
        using var window = new TestWindow(view, Width, 200);

        page.Select(0, 1000);
        Assert.True(view.PressAt(100));
        Assert.False(page.HasSelection); // 押すと選択を外す
        Assert.Equal(FrameAt(page, 100), view.Anchor);

        view.DragTo(300, false); // ボタンを押していない
        Assert.False(page.HasSelection);
        view.DragTo(300, true);
        Assert.Equal(FrameAt(page, 100), page.SelectionStart);
        Assert.Equal(FrameAt(page, 300), page.SelectionEnd);
        window.Render(); // 選んだ範囲を描く

        view.DragTo(50, true); // 左へ戻すと逆向きの範囲
        Assert.Equal(FrameAt(page, 50), page.SelectionStart);
        Assert.Equal(FrameAt(page, 100), page.SelectionEnd);

        view.EndDrag();
        Assert.Equal(-1, view.Anchor);
        view.DragTo(400, true); // ドラッグを終えたあとは変わらない
        Assert.Equal(FrameAt(page, 100), page.SelectionEnd);

        Assert.True(view.PressAt(-50)); // 画面の外は端にそろえる
        Assert.Equal(page.ViewStart, view.Anchor);
        Assert.True(view.PressAt(Width + 50));
        Assert.Equal(page.ViewEnd, view.Anchor);
    });

    [Fact]
    public void ホイール_拡大_縮小_左右に移動() => Ui.Run(() =>
    {
        CutPageViewModel page = Loaded();
        var view = new CutEditorView { Page = page };
        using var window = new TestWindow(view, Width, 200);
        int full = page.ViewEnd - page.ViewStart;

        Assert.True(view.WheelAt(Width / 2, 1, false));
        int zoomed = page.ViewEnd - page.ViewStart;
        Assert.True(zoomed < full);

        int start = page.ViewStart;
        Assert.True(view.WheelAt(Width / 2, -1, true));
        Assert.True(page.ViewStart > start);
        Assert.True(view.WheelAt(Width / 2, 1, true));
        Assert.Equal(start, page.ViewStart);

        Assert.True(view.WheelAt(Width / 2, -1, false));
        Assert.True(page.ViewEnd - page.ViewStart > zoomed);
        window.Render();

        // 拡大して選んだ範囲が画面の外にあるときは範囲を描かない
        page.Select(0, 100);
        for (int i = 0; i < 10; i++)
        {
            view.WheelAt(Width, 1, false);
        }

        Assert.True(page.ViewStart > 100);
        window.Render();
    });

    [Theory]
    [InlineData(Key.Delete, true)]
    [InlineData(Key.Back, true)]
    [InlineData(Key.A, false)]
    public void キー_DeleteとBackで範囲を消して詰める(Key key, bool handled) => Ui.Run(() =>
    {
        CutPageViewModel page = Loaded();
        var view = new CutEditorView { Page = page };
        int frames = page.Result!.FrameCount;
        page.Select(0, AudioClip.SampleRate / 10);

        Assert.Equal(handled, view.HandleKey(key));
        Assert.Equal(handled, page.Result!.FrameCount < frames);
    });

    [Fact]
    public void マウスとキーボードで操作する() => Ui.Run(() =>
    {
        CutPageViewModel page = Loaded();
        var view = new CutEditorView { Page = page };
        using var window = new TestWindow(view, Width, 200);
        int frames = page.Result!.FrameCount;

        // 右ボタンでは何もしない
        window.Down(100, 50, MouseButton.Right);
        window.Up(100, 50, MouseButton.Right);
        Assert.Equal(-1, view.Anchor);

        // 左ボタンでドラッグして範囲を選ぶ
        window.Down(100, 50);
        Assert.True(view.Anchor >= 0);
        Assert.True(view.IsFocused);
        window.Move(200, 50, RawInputModifiers.LeftMouseButton);
        window.Up(200, 50);
        Assert.Equal(-1, view.Anchor);
        Assert.True(page.HasSelection);

        // A キーは何もしない、Delete で消して詰める
        window.Window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        Assert.Equal(frames, page.Result!.FrameCount);
        window.Window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        TestWindow.Flush();
        Assert.True(page.Result!.FrameCount < frames);

        // ホイールで拡大
        int full = page.ViewEnd - page.ViewStart;
        window.Wheel(Width / 2, 50, 1);
        Assert.True(page.ViewEnd - page.ViewStart < full);

        // 音がないときのホイールは処理しない
        var empty = new CutEditorView { Page = new CutPageViewModel(new FakeStatus()) };
        window.Window.Content = empty;
        TestWindow.Flush();
        window.Wheel(Width / 2, 50, 1);
        window.Down(100, 50); // 音がないときは押してもドラッグを始めない
        window.Up(100, 50);
        Assert.Equal(-1, empty.Anchor);

        // 捕まえが外れたらドラッグをやめる
        window.Window.Content = view;
        TestWindow.Flush();
        window.Down(100, 50);
        Assert.True(view.Anchor >= 0);
        window.Window.Content = null;
        TestWindow.Flush();
        Assert.Equal(-1, view.Anchor);
    });

    [Fact]
    public void ページを替えると古いページの変化では描き直さない() => Ui.Run(() =>
    {
        CutPageViewModel first = Loaded();
        CutPageViewModel second = Loaded();
        var view = new CutEditorView { Page = first };
        using var window = new TestWindow(view, Width, 200);
        view.Page = second;
        first.Select(0, 100); // 古いページは見ていない（例外にならない）
        view.Page = null;
        second.Select(0, 100);
        window.Render();
        Assert.Null(view.Page);
    });

    [Fact]
    public void 狭すぎると描かない() => Ui.Run(() =>
    {
        var view = new CutEditorView { Page = Loaded() };
        using var window = new TestWindow(view, 1, 200);
        window.Render();
        Assert.NotNull(view.Page);
    });
}
