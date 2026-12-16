using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>つまみのテスト。</summary>
public class KnobControlTests
{
    [Fact]
    public void 指定がないときの値() => Ui.Run(() =>
    {
        var knob = new KnobControl();
        Assert.Equal(KnobControl.DefaultMaximum, knob.Maximum);
        Assert.Equal(KnobControl.DefaultSmallChange, knob.SmallChange);
        Assert.Equal(KnobControl.DefaultSize, knob.Width);
        Assert.Equal(KnobControl.DefaultSize, knob.Height);
        Assert.True(knob.Focusable);
        Assert.Equal(0, knob.DefaultValue);
        knob.DefaultValue = 0.3;
        Assert.Equal(0.3, knob.DefaultValue);
    });

    [Theory]
    [InlineData(0.5, 100, false, 1.0)] // 半分動かすと 0.5 増える
    [InlineData(0.5, 100, true, 0.55)] // Shift は 10 分の 1
    [InlineData(0.5, 1000, false, 1.0)] // 上限で止まる
    [InlineData(0.5, -1000, false, 0.0)] // 下限で止まる
    public void ドラッグの量から値を求める(double start, double delta, bool fine, double expected) =>
        Assert.Equal(expected, KnobControl.ValueFromDrag(start, delta, 0, 1, fine), 6);

    [Theory]
    [InlineData(120, false, 0.6)]
    [InlineData(-120, false, 0.4)]
    [InlineData(0, false, 0.5)]
    [InlineData(120, true, 0.51)]
    public void ホイールで値を求める(double delta, bool fine, double expected) =>
        Assert.Equal(expected, KnobControl.ValueFromWheel(0.5, delta, 0.1, 0, 1, fine), 6);

    [Fact]
    public void ホイールでも範囲に収める() =>
        Assert.Equal(1, KnobControl.ValueFromWheel(0.99, 1, 0.1, 0, 1, false));

    [Theory]
    [InlineData(48, 0.5)] // 通常（値の輪あり）
    [InlineData(48, 0)] // 値が最小（値の輪を描かない）
    [InlineData(10, 0.5)] // 小さくてつまみの本体を描けない
    [InlineData(4, 0.5)] // 小さすぎて何も描かない
    public void 大きさと値によらず描ける(double size, double value) => Ui.Run(() =>
    {
        using var w = new TestWindow(new KnobControl { Width = size, Height = size, Value = value });
        w.Render();
    });

    [Fact]
    public void 上へドラッグすると値が増え離すと止まる() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.2 };
        using var w = new TestWindow(knob);
        w.Move(150, 100); // 押していないときは動かない
        Assert.Equal(0.2, knob.Value);
        w.Down(150, 100);
        Assert.True(knob.IsDragging);
        Assert.True(knob.IsFocused);
        w.Move(150, 60);
        Assert.Equal(0.4, knob.Value, 6);
        w.Move(150, 60, RawInputModifiers.Shift);
        Assert.Equal(0.22, knob.Value, 6);
        w.Up(150, 60);
        Assert.False(knob.IsDragging);
        w.Move(150, 0);
        Assert.Equal(0.22, knob.Value, 6);
    });

    [Fact]
    public void 左以外のボタンでは動かない() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.2 };
        using var w = new TestWindow(knob);
        w.Down(150, 100, MouseButton.Right);
        Assert.False(knob.IsDragging);
        w.Up(150, 100, MouseButton.Right);
    });

    [Fact]
    public void ダブルクリックで既定値に戻る() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.9, DefaultValue = 0.25 };
        using var w = new TestWindow(knob);
        w.Down(150, 100);
        w.Up(150, 100);
        w.Down(150, 100);
        Assert.Equal(0.25, knob.Value);
        Assert.False(knob.IsDragging);
        w.Up(150, 100);
    });

    [Fact]
    public void ホイールで値が変わる() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.5 };
        using var w = new TestWindow(knob);
        w.Wheel(150, 100, 1);
        Assert.Equal(0.51, knob.Value, 6);
        w.Wheel(150, 100, -1, RawInputModifiers.Shift);
        Assert.Equal(0.509, knob.Value, 6);
    });

    [Fact]
    public void つかみを失うとドラッグをやめる() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.5 };
        using var w = new TestWindow(knob);
        w.Down(150, 100);
        Assert.True(knob.IsDragging);
        w.Window.Content = null; // 画面から外すとつかみが外れる
        TestWindow.Flush();
        Assert.False(knob.IsDragging);
    });

    // ---- キーボード操作・数値入力・フォーカスの枠（Issue #127、共通基盤テスト仕様書 3.23） ----

    private static void Press(TestWindow w, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        w.Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        TestWindow.Flush();
    }

    private static (KnobControl Knob, TestWindow Window) ShowFocused(double value = 0.5, bool input = true)
    {
        var knob = new KnobControl { Value = value, DefaultValue = 0.25, SmallChange = 0.1, IsValueInputEnabled = input };
        var w = new TestWindow(knob);
        knob.Focus();
        TestWindow.Flush();
        return (knob, w);
    }

    [Fact]
    public void 数値入力は指定がなければ使えない() => Ui.Run(() =>
    {
        var knob = new KnobControl();
        Assert.False(knob.IsValueInputEnabled);
        Assert.False(knob.IsEditing);
        Assert.Null(knob.InputBox);
        Assert.Null(knob.FocusAdorner);
    });

    [Theory]
    [InlineData(Key.Up, RawInputModifiers.None, 0.6)]
    [InlineData(Key.Right, RawInputModifiers.None, 0.6)]
    [InlineData(Key.Down, RawInputModifiers.None, 0.4)]
    [InlineData(Key.Left, RawInputModifiers.None, 0.4)]
    [InlineData(Key.Up, RawInputModifiers.Shift, 0.51)]
    [InlineData(Key.PageUp, RawInputModifiers.None, 0.6)]
    [InlineData(Key.PageDown, RawInputModifiers.None, 0.4)]
    [InlineData(Key.Home, RawInputModifiers.None, 0.25)]
    [InlineData(Key.Up, RawInputModifiers.Control, 0.5)] // Ctrl 付きはショートカットに回す
    [InlineData(Key.A, RawInputModifiers.None, 0.5)] // 扱わないキー
    public void フォーカス中のキーで値が変わる(Key key, RawInputModifiers modifiers, double expected) => Ui.Run(() =>
    {
        (KnobControl knob, TestWindow w) = ShowFocused();
        using (w)
        {
            Press(w, key, modifiers);
            Assert.Equal(expected, knob.Value, 6);
        }
    });

    [Fact]
    public void ほかの部品が先に処理したキーは扱わない() => Ui.Run(() =>
    {
        (KnobControl knob, TestWindow w) = ShowFocused();
        using (w)
        {
            w.Window.AddHandler(InputElement.KeyDownEvent, (_, e) => e.Handled = true, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
            Press(w, Key.Up);
            Assert.Equal(0.5, knob.Value, 6);
        }
    });

    [Theory]
    [InlineData(Key.Up, KeyModifiers.None, false, true)]
    [InlineData(Key.Home, KeyModifiers.Shift, false, true)]
    [InlineData(Key.Up, KeyModifiers.Alt, false, false)]
    [InlineData(Key.Enter, KeyModifiers.None, true, true)]
    [InlineData(Key.Enter, KeyModifiers.None, false, false)]
    [InlineData(Key.Space, KeyModifiers.None, true, false)]
    public void メイン画面より優先するキーか(Key key, KeyModifiers modifiers, bool input, bool expected) => Ui.Run(() =>
        Assert.Equal(expected, new KnobControl { IsValueInputEnabled = input }.HandlesKey(key, modifiers)));

    [Fact]
    public void Enterで入力欄を出し数値で確定する() => Ui.Run(() =>
    {
        var knob = new KnobControl { Minimum = -24, Maximum = 6, Value = 0, IsValueInputEnabled = true };
        using var w = new TestWindow(knob);
        knob.Focus();
        TestWindow.Flush();
        Press(w, Key.Enter);
        Assert.True(knob.IsEditing);
        Assert.Equal("0", knob.InputBox!.Text);
        Assert.True(knob.InputBox.IsFocused);

        knob.InputBox.Text = "-6 dB";
        knob.InputBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        TestWindow.Flush();
        Assert.False(knob.IsEditing);
        Assert.Equal(-6, knob.Value, 6);
        Assert.True(knob.IsFocused); // つまみにフォーカスが戻り、続けて矢印キーで動かせる
        w.Render(); // フォーカスの枠を描く
    });

    [Fact]
    public void F2でも入力欄を出し範囲外は端に合わせる() => Ui.Run(() =>
    {
        (KnobControl knob, TestWindow w) = ShowFocused();
        using (w)
        {
            Press(w, Key.F2);
            Assert.True(knob.IsEditing);
            knob.InputBox!.Text = "99";
            Assert.True(knob.CommitValueInput());
            Assert.Equal(1, knob.Value);
        }
    });

    [Fact]
    public void Escで取り消すと値は変わらない() => Ui.Run(() =>
    {
        (KnobControl knob, TestWindow w) = ShowFocused();
        using (w)
        {
            knob.BeginValueInput();
            knob.InputBox!.Text = "0.9";
            knob.InputBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            TestWindow.Flush();
            Assert.False(knob.IsEditing);
            Assert.Equal(0.5, knob.Value);
            Assert.True(knob.IsFocused);
        }
    });

    [Fact]
    public void 入力欄のほかのキーは閉じない() => Ui.Run(() =>
    {
        (KnobControl knob, TestWindow w) = ShowFocused();
        using (w)
        {
            knob.BeginValueInput();
            knob.InputBox!.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.D5 });
            Assert.True(knob.IsEditing);
            knob.CancelValueInput();
        }
    });

    [Fact]
    public void 読めない文字では値を変えずに閉じる() => Ui.Run(() =>
    {
        (KnobControl knob, TestWindow w) = ShowFocused();
        using (w)
        {
            knob.BeginValueInput();
            knob.InputBox!.Text = "abc";
            Assert.False(knob.CommitValueInput());
            Assert.False(knob.IsEditing);
            Assert.Equal(0.5, knob.Value);
        }
    });

    [Fact]
    public void 入力欄からフォーカスが外れると確定する() => Ui.Run(() =>
    {
        var other = new Button();
        var knob = new KnobControl { Value = 0.5, IsValueInputEnabled = true };
        using var w = new TestWindow(new StackPanel { Children = { knob, other } });
        knob.BeginValueInput();
        TestWindow.Flush();
        knob.InputBox!.Text = "0.7";
        other.Focus();
        TestWindow.Flush();
        Assert.False(knob.IsEditing);
        Assert.Equal(0.7, knob.Value, 6);
        Assert.True(other.IsFocused); // フォーカスを移した先から奪わない
    });

    [Fact]
    public void 入力欄が外から閉じられても確定する() => Ui.Run(() =>
    {
        (KnobControl knob, TestWindow w) = ShowFocused();
        using (w)
        {
            knob.BeginValueInput();
            knob.InputBox!.Text = "0.3";
            var popup = (global::Avalonia.Controls.Primitives.Popup)knob.InputBox.Parent!;
            popup.IsOpen = false; // 欄の外をクリックしたときと同じ閉じ方
            TestWindow.Flush();
            Assert.False(knob.IsEditing);
            Assert.Equal(0.3, knob.Value, 6);

            // 2 回目は同じ欄を使い回す
            knob.BeginValueInput();
            Assert.Same(popup, knob.InputBox.Parent);
            Assert.Equal("0.3", knob.InputBox.Text);
            knob.CancelValueInput();
        }
    });

    [Fact]
    public void 使えないときや入力中は入力欄を出し直さない() => Ui.Run(() =>
    {
        (KnobControl knob, TestWindow w) = ShowFocused(input: false);
        using (w)
        {
            Press(w, Key.Enter);
            knob.BeginValueInput();
            Assert.False(knob.IsEditing);
            Assert.Null(knob.InputBox);

            knob.IsValueInputEnabled = true;
            knob.BeginValueInput();
            knob.InputBox!.Text = "0.8";
            knob.BeginValueInput(); // 入力中にもう一度出しても文字は消えない
            Assert.Equal("0.8", knob.InputBox.Text);
            knob.CancelValueInput();
        }
    });

    [Fact]
    public void 入力していないときの確定と取り消しは何もしない() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.4 };
        Assert.False(knob.CommitValueInput());
        knob.CancelValueInput();
        Assert.Equal(0.4, knob.Value);
    });

    [Fact]
    public void フォーカスがないときも描ける() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.4 };
        using var w = new TestWindow(knob);
        Assert.False(knob.IsFocused);
        w.Render();
    });
}
