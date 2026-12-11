using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>
/// つまみ（KnobControl）のテスト。
/// 「エフェクトのつまみの最大が 1 になる」不具合（コンストラクターでのローカル値が DataTemplate・スタイルの指定に勝っていた）の再発防止。
/// 条件の組み合わせは docs/tests/共通基盤_テスト仕様書.md の 3.18 の MCC 表を参照。
/// </summary>
public class KnobControlTests
{
    private const string Ns =
        "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
        "xmlns:c='clr-namespace:MusicSoftware.Shared.Wpf.Controls;assembly=MusicSoftware.Shared.Wpf'";

    /// <summary>録音・エフェクト画面と同じ形のパラメーター（ディストーションのドライブ相当）。</summary>
    public sealed class ParameterStub : INotifyPropertyChanged
    {
        private double _value = 20;

        public event PropertyChangedEventHandler? PropertyChanged;

        public double Min { get; set; }

        public double Max { get; set; } = 40;

        public double Default { get; set; } = 20;

        public double SmallChange { get; set; } = 0.1;

        public double Value
        {
            get => _value;
            set
            {
                _value = value;
                OnPropertyChanged();
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    // DataTemplate で表示して、中のつまみを取り出す
    private static KnobControl ShowInTemplate(string knobXaml, object content)
    {
        var template = (DataTemplate)XamlReader.Parse($"<DataTemplate {Ns}>{knobXaml}</DataTemplate>");
        var host = new ContentControl { Content = content, ContentTemplate = template };
        host.Measure(new Size(400, 400));
        host.Arrange(new Rect(0, 0, 400, 400));
        host.UpdateLayout();
        return FindKnob(host) ?? throw new InvalidOperationException("つまみが見つかりません。");
    }

    private static KnobControl? FindKnob(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is KnobControl knob)
            {
                return knob;
            }

            if (FindKnob(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static void Wheel(KnobControl knob, int delta)
        => knob.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.MouseWheelEvent });

    // ---- 何も指定しないとき（既定値） ----
    [Fact]
    public void 指定がないときは最大1_刻み0_01_大きさ48()
        => Sta.Run(() =>
        {
            var knob = new KnobControl();
            Assert.Equal(0, knob.Minimum);
            Assert.Equal(KnobControl.DefaultMaximum, knob.Maximum);
            Assert.Equal(1, knob.Maximum);
            Assert.Equal(0.01, knob.SmallChange);
            Assert.Equal(48, knob.Width);
            Assert.Equal(48, knob.Height);
            Assert.True(knob.Focusable);

            // 既定値なので、ローカル値としては何も入っていない（テンプレート・スタイルの指定を邪魔しない）
            Assert.Equal(DependencyProperty.UnsetValue, knob.ReadLocalValue(System.Windows.Controls.Primitives.RangeBase.MaximumProperty));
            Assert.Equal(DependencyProperty.UnsetValue, knob.ReadLocalValue(System.Windows.Controls.Primitives.RangeBase.SmallChangeProperty));
            Assert.Equal(DependencyProperty.UnsetValue, knob.ReadLocalValue(FrameworkElement.WidthProperty));
            Assert.Equal(DependencyProperty.UnsetValue, knob.ReadLocalValue(FrameworkElement.HeightProperty));
        });

    // ---- DataTemplate の中で結びつけた最大・刻み・大きさが効く（不具合の再発防止） ----
    [Fact]
    public void DataTemplateで結びつけた最大と刻みが効く_ディストーションのドライブ()
        => Sta.Run(() =>
        {
            var parameter = new ParameterStub();
            KnobControl knob = ShowInTemplate(
                "<c:KnobControl Minimum='{Binding Min}' Maximum='{Binding Max}' DefaultValue='{Binding Default}' " +
                "Value='{Binding Value, Mode=TwoWay}' SmallChange='{Binding SmallChange}' />",
                parameter);

            Assert.Equal(0, knob.Minimum);
            Assert.Equal(40, knob.Maximum);
            Assert.Equal(20, knob.Value);
            Assert.Equal(20, knob.DefaultValue);
            Assert.Equal(0.1, knob.SmallChange);
            Assert.Equal(20, parameter.Value);
        });

    [Fact]
    public void DataTemplateで負の最小と1より大きい最大が効く_ディストーションの出力()
        => Sta.Run(() =>
        {
            var parameter = new ParameterStub { Min = -24, Max = 6, Default = -6, Value = -6 };
            KnobControl knob = ShowInTemplate(
                "<c:KnobControl Minimum='{Binding Min}' Maximum='{Binding Max}' Value='{Binding Value, Mode=TwoWay}' />",
                parameter);

            Assert.Equal(-24, knob.Minimum);
            Assert.Equal(6, knob.Maximum);
            Assert.Equal(-6, knob.Value);
        });

    [Fact]
    public void DataTemplateで指定した大きさが効く_ミキサーのインサート()
        => Sta.Run(() =>
        {
            KnobControl knob = ShowInTemplate(
                "<c:KnobControl Minimum='{Binding Min}' Maximum='{Binding Max}' Value='{Binding Value}' Width='40' Height='34' />",
                new ParameterStub());

            Assert.Equal(40, knob.Maximum);
            Assert.Equal(40, knob.Width);
            Assert.Equal(34, knob.Height);
        });

    [Fact]
    public void DataTemplateで最大を指定しないときは既定の1()
        => Sta.Run(() =>
        {
            KnobControl knob = ShowInTemplate("<c:KnobControl Value='{Binding Value}' />", new ParameterStub { Value = 0.5 });

            Assert.Equal(1, knob.Maximum);
            Assert.Equal(0.01, knob.SmallChange);
            Assert.Equal(48, knob.Width);
            Assert.Equal(0.5, knob.Value);
        });

    // ---- スタイルの Setter が効く（シンセ画面の Width/Height=40） ----
    [Fact]
    public void スタイルのSetterで大きさと最大を変えられる()
        => Sta.Run(() =>
        {
            var style = new Style(typeof(KnobControl));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 40.0));
            style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 40.0));
            style.Setters.Add(new Setter(System.Windows.Controls.Primitives.RangeBase.MaximumProperty, 12.0));
            var knob = new KnobControl { Style = style };

            Assert.Equal(40, knob.Width);
            Assert.Equal(40, knob.Height);
            Assert.Equal(12, knob.Maximum);
        });

    // ---- 直接の指定（シンセ画面の XAML の書き方）は今まで通り効く ----
    [Fact]
    public void 直接指定した最大と最小が効く()
        => Sta.Run(() =>
        {
            var knob = new KnobControl { Minimum = -24, Maximum = 24, SmallChange = 1, Value = 7, Width = 30 };

            Assert.Equal(-24, knob.Minimum);
            Assert.Equal(24, knob.Maximum);
            Assert.Equal(1, knob.SmallChange);
            Assert.Equal(7, knob.Value);
            Assert.Equal(30, knob.Width);
            Assert.Equal(48, knob.Height);
        });

    // ---- 触ったとき（ホイール）に最大 1 で切られない ----
    [Fact]
    public void ホイールで上げると最大40まで上がり_値が元のパラメーターへ戻る()
        => Sta.Run(() =>
        {
            var parameter = new ParameterStub();
            KnobControl knob = ShowInTemplate(
                "<c:KnobControl Minimum='{Binding Min}' Maximum='{Binding Max}' Value='{Binding Value, Mode=TwoWay}' SmallChange='{Binding SmallChange}' />",
                parameter);

            // 1回で範囲の 10%（4 dB）上がる
            Wheel(knob, 120);
            Assert.Equal(24, knob.Value, 6);
            Assert.Equal(24, parameter.Value, 6);

            // 上げ続けても最大 40 で止まる（1 にはならない）
            for (int i = 0; i < 10; i++)
            {
                Wheel(knob, 120);
            }

            Assert.Equal(40, knob.Value, 6);
            Assert.Equal(40, parameter.Value, 6);
        });

    [Fact]
    public void ホイールで下げると最小で止まる()
        => Sta.Run(() =>
        {
            var parameter = new ParameterStub { Min = -24, Max = 6, Value = -6 };
            KnobControl knob = ShowInTemplate(
                "<c:KnobControl Minimum='{Binding Min}' Maximum='{Binding Max}' Value='{Binding Value, Mode=TwoWay}' SmallChange='{Binding SmallChange}' />",
                parameter);

            // 1回で範囲（30 dB）の 10% = 3 dB 下がる
            Wheel(knob, -120);
            Assert.Equal(-9, parameter.Value, 6);

            for (int i = 0; i < 10; i++)
            {
                Wheel(knob, -120);
            }

            Assert.Equal(-24, parameter.Value, 6);
        });

    // ---- キーボード操作・数値入力・フォーカスの枠（Issue #127、共通基盤テスト仕様書 3.23） ----
    // 計算の網羅は MusicSoftware.Core.Tests の KnobInputTests、同じ動きの Mac 版は Shared.Avalonia.Tests で確認している。

    // つまみを置いた窓を出して action を実行し、最後に閉じる
    private static void WithWindow(KnobControl knob, Action action)
    {
        var window = new Window { Width = 200, Height = 150, ShowInTaskbar = false, Content = knob };
        window.Show();
        try
        {
            action();
        }
        finally
        {
            knob.CancelValueInput();
            window.Close();
        }
    }

    private static void Flush()
        => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));

    private static void RaiseKey(UIElement target, Key key)
    {
        PresentationSource source = PresentationSource.FromVisual(target) ?? throw new InvalidOperationException("表示されていません。");
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    }

    [Fact]
    public void 数値入力は指定がなければ使えず_標準のフォーカス枠は出さない()
        => Sta.Run(() =>
        {
            var knob = new KnobControl();
            Assert.False(knob.IsValueInputEnabled);
            Assert.False(knob.IsEditing);
            Assert.Null(knob.InputBox);
            Assert.Same(KnobControl.NoFocusVisualStyle, knob.FocusVisualStyle);
            Assert.Empty(knob.FocusVisualStyle.Setters);
        });

    [Theory]
    [InlineData(Key.Up, ModifierKeys.None, 0.6)]
    [InlineData(Key.Right, ModifierKeys.None, 0.6)]
    [InlineData(Key.Down, ModifierKeys.None, 0.4)]
    [InlineData(Key.Left, ModifierKeys.None, 0.4)]
    [InlineData(Key.Up, ModifierKeys.Shift, 0.51)]
    [InlineData(Key.PageUp, ModifierKeys.None, 0.6)]
    [InlineData(Key.PageDown, ModifierKeys.None, 0.4)]
    [InlineData(Key.Home, ModifierKeys.None, 0.25)]
    [InlineData(Key.Up, ModifierKeys.Control, 0.5)]
    [InlineData(Key.A, ModifierKeys.None, 0.5)]
    public void キーで値が変わる(Key key, ModifierKeys modifiers, double expected)
        => Sta.Run(() =>
        {
            var knob = new KnobControl { Value = 0.5, DefaultValue = 0.25, SmallChange = 0.1 };
            bool handled = knob.HandleKey(key, modifiers);
            Assert.Equal(expected != 0.5, handled);
            Assert.Equal(expected, knob.Value, 6);
        });

    [Theory]
    [InlineData(Key.Up, ModifierKeys.None, false, true)]
    [InlineData(Key.Up, ModifierKeys.Alt, false, false)]
    [InlineData(Key.Enter, ModifierKeys.None, true, true)]
    [InlineData(Key.Enter, ModifierKeys.None, false, false)]
    [InlineData(Key.Space, ModifierKeys.None, true, false)]
    public void メイン画面より優先するキーか(Key key, ModifierKeys modifiers, bool input, bool expected)
        => Sta.Run(() => Assert.Equal(expected, new KnobControl { IsValueInputEnabled = input }.HandlesKey(key, modifiers)));

    [Fact]
    public void 押したキーがつまみに届くと値が変わる()
        => Sta.Run(() =>
        {
            var knob = new KnobControl { Value = 0.5, SmallChange = 0.1 };
            WithWindow(knob, () =>
            {
                RaiseKey(knob, Key.Up);
                Assert.Equal(0.6, knob.Value, 6);
                RaiseKey(knob, Key.Space); // 扱わないキー
                Assert.Equal(0.6, knob.Value, 6);
            });
        });

    [Fact]
    public void Enterで入力欄を出し数値で確定する_ディストーションの出力()
        => Sta.Run(() =>
        {
            var knob = new KnobControl { Minimum = -24, Maximum = 6, Value = 0, IsValueInputEnabled = true };
            WithWindow(knob, () =>
            {
                RaiseKey(knob, Key.Enter);
                Assert.True(knob.IsEditing);
                Assert.Equal("0", knob.InputBox!.Text);

                knob.InputBox.Text = "-6 dB";
                RaiseKey(knob.InputBox, Key.Enter);
                Assert.False(knob.IsEditing);
                Assert.Equal(-6, knob.Value, 6);
            });
        });

    [Fact]
    public void Escで取り消すと値は変わらず_ほかのキーでは閉じない()
        => Sta.Run(() =>
        {
            var knob = new KnobControl { Value = 0.5, IsValueInputEnabled = true };
            WithWindow(knob, () =>
            {
                knob.HandleKey(Key.F2, ModifierKeys.None);
                knob.InputBox!.Text = "0.9";
                RaiseKey(knob.InputBox, Key.D5);
                Assert.True(knob.IsEditing);
                RaiseKey(knob.InputBox, Key.Escape);
                Assert.False(knob.IsEditing);
                Assert.Equal(0.5, knob.Value);
            });
        });

    [Fact]
    public void 範囲外は端に合わせ_読めない文字では値を変えない()
        => Sta.Run(() =>
        {
            var knob = new KnobControl { Value = 0.5, IsValueInputEnabled = true };
            WithWindow(knob, () =>
            {
                knob.BeginValueInput();
                knob.InputBox!.Text = "abc";
                Assert.False(knob.CommitValueInput());
                Assert.Equal(0.5, knob.Value);

                knob.BeginValueInput(); // 2 回目は同じ欄を使い回す
                knob.InputBox.Text = "99";
                Assert.True(knob.CommitValueInput());
                Assert.Equal(1, knob.Value);
            });
        });

    [Fact]
    public void 入力欄が外から閉じられても確定する()
        => Sta.Run(() =>
        {
            var knob = new KnobControl { Value = 0.5, IsValueInputEnabled = true };
            WithWindow(knob, () =>
            {
                knob.BeginValueInput();
                knob.InputBox!.Text = "0.3";
                var popup = (System.Windows.Controls.Primitives.Popup)knob.InputBox.Parent;
                popup.IsOpen = false; // 欄の外をクリックしたときと同じ閉じ方
                Flush(); // Closed は後から届く
                Assert.False(knob.IsEditing);
                Assert.Equal(0.3, knob.Value, 6);
            });
        });

    [Fact]
    public void 使えないときや入力中は入力欄を出し直さず_入力していないときの確定と取り消しは何もしない()
        => Sta.Run(() =>
        {
            var knob = new KnobControl { Value = 0.4 };
            Assert.False(knob.HandleKey(Key.Enter, ModifierKeys.None));
            knob.BeginValueInput();
            Assert.False(knob.IsEditing);
            Assert.False(knob.CommitValueInput());
            knob.CancelValueInput();
            Assert.Equal(0.4, knob.Value);

            knob.IsValueInputEnabled = true;
            WithWindow(knob, () =>
            {
                knob.BeginValueInput();
                knob.InputBox!.Text = "0.8";
                knob.BeginValueInput(); // 入力中にもう一度出しても文字は消えない
                Assert.Equal("0.8", knob.InputBox.Text);
            });
        });

    [Fact]
    public void フォーカスの有無によらず描ける()
        => Sta.Run(() =>
        {
            var knob = new KnobControl { Value = 0.4 };
            WithWindow(knob, () =>
            {
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(knob);
                knob.Focus();
                knob.InvalidateVisual();
                bitmap.Render(knob);
            });
        });
}
