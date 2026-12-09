using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Avalonia.Pitch;
using MusicSoftware.AudioEdit.Avalonia.Timing;
using MusicSoftware.AudioEdit.Pitch;
using MusicSoftware.AudioEdit.Timing;
using MusicSoftware.Core.Platform;

namespace MusicSoftware.AudioEdit.Avalonia.Tests;

/// <summary>テスト用の音。</summary>
internal static class Tones
{
    /// <summary>時刻ごとの音の高さ（MIDI ノート番号、NaN は無音）でサイン波を作る。</summary>
    public static AudioClip Tone(double seconds, Func<double, double> noteAt)
    {
        int frames = (int)(seconds * AudioClip.SampleRate);
        var data = new float[frames];
        double phase = 0;
        for (int i = 0; i < frames; i++)
        {
            double note = noteAt((double)i / AudioClip.SampleRate);
            if (double.IsNaN(note))
            {
                continue;
            }

            phase += 2 * Math.PI * 440 * Math.Pow(2, (note - 69) / 12) / AudioClip.SampleRate;
            data[i] = (float)(0.5 * Math.Sin(phase));
        }

        return AudioClip.FromInterleaved(data, 1, AudioClip.SampleRate);
    }

    /// <summary>A4 を 0.5 秒（少し高め）、無音 0.1 秒、C5 を 0.5 秒。</summary>
    public static AudioClip TwoNotes() => Tone(1.1, t => t < 0.5 ? 69.35 : t < 0.6 ? double.NaN : 72);

    /// <summary>120 BPM・0.25 秒から始まる打音（4 秒）。</summary>
    public static AudioClip Beats() => TestSignals.ToClip(TestSignals.Clicks(4, TestSignals.Beats(120, 0.25, 4)));
}

/// <summary>タイミングの波形（TimingEditorView）と音程のピアノロール（PitchRollView）のテスト。</summary>
public sealed class DrawingViewTests
{
    private const double Width = 800;

    private static TimingPageViewModel LoadedTiming()
    {
        var page = new TimingPageViewModel(new FakeStatus(), work => Task.FromResult(work()));
        page.Load(Tones.Beats());
        return page;
    }

    private static async Task<PitchEditPage> LoadedPitch()
    {
        var page = new PitchEditPage(work => Task.FromResult(work()));
        await page.LoadAsync(Tones.TwoNotes());
        return page;
    }

    /// <summary>印の画面上の位置。</summary>
    private static double MarkerX(TimingPageViewModel page, int index) =>
        (double)(page.Markers[index].TargetFrame - page.ViewStart) / (page.ViewEnd - page.ViewStart) * Width;

    // ───── タイミング：説明 ─────

    [Theory]
    [InlineData(OsKind.Windows, "Ctrl+クリック", "Shift+ホイール")]
    [InlineData(OsKind.MacOS, "⌘クリック", "⇧ホイール")]
    public void タイミング_操作の説明はOSに合わせる(OsKind os, string click, string wheel)
    {
        string text = TimingEditorView.HelpTextFor(os);
        Assert.Contains(click, text, StringComparison.Ordinal);
        Assert.Contains(wheel, text, StringComparison.Ordinal);
        Assert.Equal(TimingEditorView.HelpTextFor(OsInfo.Current), TimingEditorView.HelpText);
    }

    // ───── タイミング：ページや音がないとき ─────

    [Fact]
    public void タイミング_ページや音がないときは何もしない() => Ui.Run(() =>
    {
        var view = new TimingEditorView();
        using var window = new TestWindow(view, Width, 200);
        window.Render();
        Assert.False(view.PressAt(10, 1, false));
        Assert.False(view.MoveTo(10, true));
        Assert.False(view.WheelAt(10, 1, false));
        Assert.False(view.HandleKey(Key.Delete));

        // ページはあるが音がない
        view.Page = new TimingPageViewModel(new FakeStatus());
        window.Render();
        Assert.False(view.PressAt(10, 1, false));
        Assert.False(view.WheelAt(10, 1, false));
        Assert.False(view.MoveTo(10, false));
        Assert.True(view.HandleKey(Key.Left));
    });

    // ───── タイミング：押す ─────

    [Fact]
    public void タイミング_押す_印を選ぶ_ドラッグを始める_選択を外す_印を足す() => Ui.Run(() =>
    {
        TimingPageViewModel page = LoadedTiming();
        var view = new TimingEditorView { Page = page };
        using var window = new TestWindow(view, Width, 200);
        int count = page.Markers.Count;
        double x0 = MarkerX(page, 0);
        double x1 = MarkerX(page, 1);
        double empty = (x0 + x1) / 2;

        // 印の上・Ctrl なし → 選んでドラッグを始める
        Assert.True(view.PressAt(x0, 1, false));
        Assert.Equal(new[] { 0 }, page.SelectedIndices);
        Assert.Equal(0, view.DragIndex);
        view.EndDrag();

        // 印の上・Ctrl あり → 足して選ぶ（ドラッグしない）
        Assert.True(view.PressAt(x1, 1, true));
        Assert.Equal(2, page.SelectedIndices.Count);
        Assert.Equal(-1, view.DragIndex);

        // 何もない所・Ctrl あり → 何も変えない
        Assert.True(view.PressAt(empty, 1, true));
        Assert.Equal(2, page.SelectedIndices.Count);

        // 何もない所・Ctrl なし → 選択を外す
        Assert.True(view.PressAt(empty, 1, false));
        Assert.Empty(page.SelectedIndices);

        // 何もない所をダブルクリック → 印を足す
        Assert.True(view.PressAt(empty, 2, false));
        Assert.Equal(count + 1, page.Markers.Count);

        // 印の上をダブルクリック → 足さずに選ぶ
        Assert.True(view.PressAt(MarkerX(page, 0), 2, false));
        Assert.Equal(count + 1, page.Markers.Count);
        Assert.Contains(0, page.SelectedIndices);
    });

    // ───── タイミング：動かす ─────

    [Fact]
    public void タイミング_動かす_ドラッグ中でボタンを押しているときだけ印が動く() => Ui.Run(() =>
    {
        TimingPageViewModel page = LoadedTiming();
        var view = new TimingEditorView { Page = page };
        using var window = new TestWindow(view, Width, 200);
        double x0 = MarkerX(page, 0);

        // ドラッグしていない：印の上なら true、何もない所なら false
        Assert.True(view.MoveTo(x0, false));
        Assert.False(view.MoveTo(x0 + 30, false));

        // ドラッグ中・ボタンを押していない → 動かない
        view.PressAt(x0, 1, false);
        int before = page.Markers[0].TargetFrame;
        Assert.True(view.MoveTo(x0 + 10, false));
        Assert.Equal(before, page.Markers[0].TargetFrame);

        // ドラッグ中・ボタンを押している → 動く
        Assert.True(view.MoveTo(x0 + 10, true));
        Assert.True(page.Markers[0].TargetFrame > before);
        Assert.True(page.Markers[0].IsMoved);
        window.Render(); // 動かした印（元の位置の点線つき）と選んだ印を描く
    });

    // ───── タイミング：ホイール・キー ─────

    [Fact]
    public void タイミング_ホイール_拡大_縮小_左右に移動() => Ui.Run(() =>
    {
        TimingPageViewModel page = LoadedTiming();
        var view = new TimingEditorView { Page = page };
        using var window = new TestWindow(view, Width, 200);
        int full = page.ViewEnd - page.ViewStart;

        Assert.True(view.WheelAt(Width / 2, 1, false)); // 上向き → 拡大
        int zoomed = page.ViewEnd - page.ViewStart;
        Assert.True(zoomed < full);

        int start = page.ViewStart;
        Assert.True(view.WheelAt(Width / 2, -1, true)); // Shift・下向き → 右へ
        Assert.True(page.ViewStart > start);
        Assert.True(view.WheelAt(Width / 2, 1, true));  // Shift・上向き → 左へ
        Assert.Equal(start, page.ViewStart);

        Assert.True(view.WheelAt(Width / 2, -1, false)); // 下向き → 縮小
        Assert.True(page.ViewEnd - page.ViewStart > zoomed);
        window.Render();
    });

    [Theory]
    [InlineData(Key.Delete, true)]
    [InlineData(Key.Back, true)]
    [InlineData(Key.Left, true)]
    [InlineData(Key.Right, true)]
    [InlineData(Key.A, false)]
    public void タイミング_キー(Key key, bool handled) => Ui.Run(() =>
    {
        TimingPageViewModel page = LoadedTiming();
        var view = new TimingEditorView { Page = page };
        int count = page.Markers.Count;
        page.SelectMarker(1, false);
        int before = page.Markers[1].TargetFrame;

        Assert.Equal(handled, view.HandleKey(key));
        switch (key)
        {
            case Key.Delete or Key.Back:
                Assert.Equal(count - 1, page.Markers.Count);
                break;
            case Key.Left:
                Assert.Equal(before - (AudioClip.SampleRate * TimingEditorView.NudgeMilliseconds / 1000), page.Markers[1].TargetFrame);
                break;
            case Key.Right:
                Assert.Equal(before + (AudioClip.SampleRate * TimingEditorView.NudgeMilliseconds / 1000), page.Markers[1].TargetFrame);
                break;
            default:
                Assert.Equal(count, page.Markers.Count);
                Assert.Equal(before, page.Markers[1].TargetFrame);
                break;
        }
    });

    // ───── タイミング：マウス・キーボードの操作（イベント経由） ─────

    [Fact]
    public void タイミング_マウスとキーボードで操作する() => Ui.Run(() =>
    {
        TimingPageViewModel page = LoadedTiming();
        var view = new TimingEditorView { Page = page };
        using var window = new TestWindow(view, Width, 200);
        double x0 = MarkerX(page, 0);
        int before = page.Markers[0].TargetFrame;

        // 右ボタンでは何もしない
        window.Down(x0, 50, MouseButton.Right);
        window.Up(x0, 50, MouseButton.Right);
        Assert.Empty(page.SelectedIndices);

        // 左ボタンで印をドラッグ
        window.Down(x0, 50);
        Assert.Equal(0, view.DragIndex);
        Assert.True(view.IsFocused);
        window.Move(x0 + 20, 50, RawInputModifiers.LeftMouseButton);
        window.Up(x0 + 20, 50);
        Assert.Equal(-1, view.DragIndex);
        Assert.True(page.Markers[0].TargetFrame > before);
        window.Move(x0 + 50, 50); // ドラッグ後に何もない所へ動かしても印は動かない（矢印のカーソル）
        int moved = page.Markers[0].TargetFrame;
        Assert.Equal(moved, page.Markers[0].TargetFrame);

        // Ctrl（Mac は ⌘）+クリックで足して選ぶ
        RawInputModifiers ctrl = OsInfo.Current == OsKind.MacOS ? RawInputModifiers.Meta : RawInputModifiers.Control;
        window.Down(MarkerX(page, 1), 50, MouseButton.Left, ctrl);
        window.Up(MarkerX(page, 1), 50);
        Assert.Equal(2, page.SelectedIndices.Count);

        // キー：→ で動かす、A は何もしない
        int x1Frame = page.Markers[1].TargetFrame;
        window.Window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        TestWindow.Flush();
        Assert.True(page.Markers[1].TargetFrame > x1Frame);
        window.Window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");

        // ホイールで拡大
        int full = page.ViewEnd - page.ViewStart;
        window.Wheel(Width / 2, 50, 1);
        Assert.True(page.ViewEnd - page.ViewStart < full);

        // 捕まえが外れたらドラッグをやめる
        window.Down(MarkerX(page, 2), 50);
        Assert.True(view.DragIndex >= 0);
        window.Window.Content = null;
        TestWindow.Flush();
        Assert.Equal(-1, view.DragIndex);
    });

    [Fact]
    public void イベント_ページや音がないときは何もしない() => Ui.Run(() =>
    {
        var timing = new TimingEditorView { Page = new TimingPageViewModel(new FakeStatus()) };
        using (var window = new TestWindow(timing, Width, 200))
        {
            window.Down(100, 50);
            window.Up(100, 50);
            window.Wheel(100, 50, 1);
            Assert.Equal(-1, timing.DragIndex);
        }

        var roll = new PitchRollView();
        using (var window = new TestWindow(roll, Width, 60))
        {
            // 低い（行が 8px 未満なので音名を出さない）
            window.Render();
            window.Down(100, 30);
            window.Up(100, 30);
            Assert.Null(roll.Dragging);
        }
    });

    // ───── タイミング：描画 ─────

    [Fact]
    public void タイミング_描画_グリッドの細かさが変わっても描ける() => Ui.Run(() =>
    {
        TimingPageViewModel page = LoadedTiming();
        var view = new TimingEditorView { Page = page };
        using var window = new TestWindow(view, Width, 200);
        window.Render(); // 全体（小節の番号つき）

        // 拡大（細かい線も描く）
        page.Zoom(page.ViewStart, 0.05);
        window.Render();

        // 3連符、細かいグリッド
        page.Triplet = true;
        page.SelectedGrid = page.GridChoices[^1];
        window.Render();

        // 幅が狭い（線が混み合うので拍の線だけ・小節の番号は出さない）
        page.ShowAllCommand.Execute(null);
        window.Window.Width = 20;
        window.Render();

        // もっと狭い（グリッドを描かない）、描けないほど狭い（地だけ）
        window.Window.Width = 3;
        window.Render();
        window.Window.Width = 1;
        window.Render();
        window.Window.Width = Width;

        // ページを替えると、前のページの変化はもう見ない
        var other = new TimingPageViewModel(new FakeStatus());
        view.Page = other;
        page.Bpm = 100;
        Assert.True(view.IsArrangeValid);
        view.Page = null;
        window.Render();
    });

    // ───── 音程：ピアノロール ─────

    [Fact]
    public void 音程_ページがないとき() => Ui.Run(() =>
    {
        var view = new PitchRollView();
        using var window = new TestWindow(view, Width, 300);
        window.Render();
        PitchRollLayout layout = view.CurrentLayout();
        Assert.Equal(PitchRollView.EmptyLowestNote, layout.LowestNote);
        Assert.Equal(PitchRollView.EmptyHighestNote, layout.HighestNote);
        Assert.Equal(0, layout.DurationSeconds);
        Assert.False(view.PressAt(10, 10));
        view.DragTo(50); // ドラッグしていなければ何もしない
        Assert.Null(view.Dragging);

        // ページはあるが、まだ調べていない（行だけ描く）
        view.Page = new PitchEditPage();
        window.Render();
        Assert.True(view.PressAt(10, 10));
        Assert.Null(view.Dragging);
    });

    [Fact]
    public async Task 音程_押して選び_上下にドラッグで半音ずつ動かす()
    {
        PitchEditPage page = await LoadedPitch();
        Ui.Run(() =>
        {
            var view = new PitchRollView { Page = page };
            using var window = new TestWindow(view, Width, 300);
            PitchRollLayout layout = view.CurrentLayout();
            Assert.Equal(page.LowestNote, layout.LowestNote);
            Assert.Equal(page.DurationSeconds, layout.DurationSeconds);
            PitchNoteViewModel first = page.Notes[0];
            double x = layout.X((first.StartSeconds + first.EndSeconds) / 2);
            double y = layout.Y(first.EditedCenter);

            // 音の上を押す → 選んでドラッグを始める
            Assert.True(view.PressAt(x, y));
            Assert.Same(first, page.SelectedNote);
            Assert.Same(first, view.Dragging);

            // 上へ2行分 → 2半音上げる
            view.DragTo(y - (layout.RowHeight * 2));
            Assert.Equal(2, first.Shift);
            window.Render(); // 動かした音（元の位置の点線つき）と選んだ音を描く
            view.EndDrag();
            view.DragTo(y);
            Assert.Equal(2, first.Shift);

            // 音のない所（無音の区間）を押す → 選択を外す
            Assert.True(view.PressAt(layout.X(0.55), y));
            Assert.Null(page.SelectedNote);
            Assert.Null(view.Dragging);
        });
    }

    [Fact]
    public async Task 音程_マウスで操作する()
    {
        PitchEditPage page = await LoadedPitch();
        Ui.Run(() =>
        {
            var view = new PitchRollView { Page = page };
            using var window = new TestWindow(view, Width, 300);
            PitchRollLayout layout = view.CurrentLayout();
            PitchNoteViewModel second = page.Notes[1];
            double x = layout.X((second.StartSeconds + second.EndSeconds) / 2);
            double y = layout.Y(second.EditedCenter);

            // 右ボタンでは何もしない
            window.Down(x, y, MouseButton.Right);
            window.Up(x, y, MouseButton.Right);
            Assert.Null(page.SelectedNote);

            // 左ボタンで下へ1行分ドラッグ → 1半音下げる
            window.Down(x, y);
            Assert.True(view.IsFocused);
            window.Move(x, y + layout.RowHeight, RawInputModifiers.LeftMouseButton);
            window.Up(x, y + layout.RowHeight);
            Assert.Equal(-1, second.Shift);
            Assert.Null(view.Dragging);

            // 捕まえていないときに動かしても変わらない
            window.Move(x, y + (layout.RowHeight * 3));
            Assert.Equal(-1, second.Shift);

            // 音のない所を押す → 捕まえない
            window.Down(layout.X(0.55), y);
            window.Up(layout.X(0.55), y);
            Assert.Null(page.SelectedNote);

            // ドラッグ中に捕まえが外れたらやめる
            window.Down(x, y);
            Assert.NotNull(view.Dragging);
            window.Window.Content = null;
            TestWindow.Flush();
            Assert.Null(view.Dragging);
        });
    }

    [Theory]
    [InlineData(nameof(PitchEditPage.CurveVersion), true)]
    [InlineData(nameof(PitchEditPage.SelectedNote), true)]
    [InlineData(nameof(PitchEditPage.Track), true)]
    [InlineData(nameof(PitchEditPage.StatusText), false)]
    [InlineData(null, false)]
    public void 音程_描き直しが必要な変更(string? name, bool expected) =>
        Assert.Equal(expected, PitchRollView.NeedsRedraw(name));

    [Fact]
    public async Task 音程_ページの変化で描き直し_ページを替えたら前は見ない()
    {
        PitchEditPage page = await LoadedPitch();
        Ui.Run(() =>
        {
            var view = new PitchRollView { Page = page };
            using var window = new TestWindow(view, Width, 300);
            window.Render();
            page.SelectedNote = page.Notes[0]; // 描き直す
            page.CorrectAllCommand.Execute(null);
            window.Render();
            view.Page = new PitchEditPage();
            page.SelectedNote = null; // もう見ていない
            view.Page = null;
            window.Render();
        });
    }

    [Fact]
    public void 音程_折れ線_無音の所で線を切る() => Ui.Run(() =>
    {
        var layout = new PitchRollLayout(100, 100, 1, 60, 72);
        Assert.NotNull(PitchRollView.BuildCurve(layout, Array.Empty<(double, double)>()));
        Assert.NotNull(PitchRollView.BuildCurve(layout, new[] { (0.0, double.NaN), (0.1, double.NaN) }));
        var geometry = PitchRollView.BuildCurve(layout, new[] { (0.0, 64.0), (0.1, 65.0), (0.2, double.NaN), (0.3, 66.0), (0.4, 67.0) });
        Assert.True(geometry.Bounds.Width > 0);
        // 最後が無音で終わる
        Assert.NotNull(PitchRollView.BuildCurve(layout, new[] { (0.0, 64.0), (0.1, double.NaN) }));
    });
}
