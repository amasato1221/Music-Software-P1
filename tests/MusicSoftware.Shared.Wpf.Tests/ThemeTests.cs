using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>
/// DAW 風のダークテーマ（DarkTheme.xaml・ThemeBrushes・TrackColorConverter・WindowTheme）のテスト。
/// 複合条件の組み合わせは docs/tests/共通基盤_テスト仕様書.md の「DAW 風の配色」の MCC 表を参照。
/// </summary>
public class ThemeTests
{
    // pack: の URI は Application を作った後でないと作れないので、使うときに作る
    private static ResourceDictionary LoadTheme()
        => new() { Source = new Uri("pack://application:,,,/MusicSoftware.Shared.Wpf;component/Theme/DarkTheme.xaml") };

    // ---- DarkTheme.xaml ----
    [Fact]
    public void テーマを読み込める_名前付きのスタイルがそろっている()
        => Sta.Run(() =>
        {
            ResourceDictionary theme = LoadTheme();
            string[] keys =
            {
                "Theme.FocusVisual", "Theme.Button", "Theme.TransportButton", "Theme.RecordToggle", "Theme.SmallToggle",
                "Theme.MuteToggle", "Theme.SoloToggle", "Theme.SegmentRadio", "Theme.ToolbarBand", "Theme.Panel", "Theme.Lcd",
                "Theme.LcdText", "Theme.HeaderText", "Theme.ModeTabItem", "Theme.ModeTabControl", "Theme.VerticalSeparator",
                "Theme.DimText", "Theme.ErrorText",
            };
            foreach (string key in keys)
            {
                Assert.IsType<Style>(theme[key]);
            }
        });

    [Fact]
    public void 標準の部品の暗黙のスタイルがある()
        => Sta.Run(() =>
        {
            ResourceDictionary theme = LoadTheme();
            Type[] types =
            {
                typeof(Button), typeof(ToggleButton), typeof(RepeatButton), typeof(TextBox), typeof(CheckBox), typeof(RadioButton),
                typeof(ScrollBar), typeof(ScrollViewer), typeof(Slider), typeof(ComboBox), typeof(ComboBoxItem), typeof(ListBox),
                typeof(ListView), typeof(ListBoxItem), typeof(ListViewItem), typeof(GridViewColumnHeader), typeof(TabControl),
                typeof(TabItem), typeof(GroupBox), typeof(Expander), typeof(Menu), typeof(ContextMenu), typeof(MenuItem),
                typeof(StatusBar), typeof(ToolTip), typeof(ProgressBar), typeof(GridSplitter), typeof(Separator),
                typeof(System.Windows.Documents.Hyperlink), typeof(StatusBarItem),
            };
            foreach (Type type in types)
            {
                Assert.IsType<Style>(theme[type]);
            }

            Assert.IsType<Style>(theme[MenuItem.SeparatorStyleKey]);
        });

    [Fact]
    public void すべての部品にテンプレートを当てても例外が出ない()
        => Sta.Run(() =>
        {
            var panel = new StackPanel { Resources = LoadTheme() };
            var list = new ListView { ItemsSource = new[] { "a", "b" } };
            var grid = new ListView { ItemsSource = new[] { "a", "b" }, View = new GridView { Columns = { new GridViewColumn { Header = "名前" } } } };
            var combo = new ComboBox { ItemsSource = new[] { "1", "2" }, SelectedIndex = 0 };
            var editable = new ComboBox { IsEditable = true, ItemsSource = new[] { "x" } };
            var menu = new Menu();
            var top = new MenuItem { Header = "ファイル" };
            top.Items.Add(new MenuItem { Header = "終了", InputGestureText = "Alt+F4", IsCheckable = true, IsChecked = true });
            top.Items.Add(new Separator());
            var sub = new MenuItem { Header = "サブ" };
            sub.Items.Add(new MenuItem { Header = "中" });
            top.Items.Add(sub);
            menu.Items.Add(top);
            var tabs = new TabControl();
            tabs.Items.Add(new TabItem { Header = "1", Content = "a" });
            var modeTabs = new TabControl { Style = (Style)panel.Resources["Theme.ModeTabControl"] };
            modeTabs.Items.Add(new TabItem { Header = "プレイヤー", Content = "a" });
            modeTabs.Items.Add(new TabItem { Header = "シンセ", Content = "b" });
            modeTabs.SelectedIndex = 0;
            var lcd = new Border { Style = (Style)panel.Resources["Theme.Lcd"], Child = new TextBlock { Text = "1 1 1", Style = (Style)panel.Resources["Theme.LcdText"] } };
            var band = new Border { Style = (Style)panel.Resources["Theme.ToolbarBand"] };

            FrameworkElement[] items =
            {
                new Button { Content = "ボタン" }, new Button { Content = "無効", IsEnabled = false },
                new ToggleButton { Content = "T", IsChecked = true },
                new ToggleButton { Content = "M", IsChecked = true, Style = (Style)panel.Resources["Theme.MuteToggle"] },
                new ToggleButton { Content = "S", Style = (Style)panel.Resources["Theme.SoloToggle"] },
                new ToggleButton { Content = "録音", IsChecked = true, Style = (Style)panel.Resources["Theme.RecordToggle"] },
                new Button { Content = "▶", Style = (Style)panel.Resources["Theme.TransportButton"] },
                new RadioButton { Content = "区切り", IsChecked = true, Style = (Style)panel.Resources["Theme.SegmentRadio"] },
                new TextBox { Text = "文字" }, new CheckBox { Content = "チェック", IsChecked = true }, new CheckBox { IsChecked = null, IsThreeState = true },
                new RadioButton { Content = "ラジオ", IsChecked = true },
                new Slider { Width = 100 }, new Slider { Width = 100, TickPlacement = TickPlacement.Both },
                new Slider { Width = 100, TickPlacement = TickPlacement.TopLeft }, new Slider { Width = 100, TickPlacement = TickPlacement.BottomRight },
                new Slider { Orientation = Orientation.Vertical, Height = 100 },
                new ScrollBar { Height = 100 }, new ScrollBar { Orientation = Orientation.Horizontal, Width = 100 },
                new ScrollViewer { Height = 30, Content = new Border { Height = 100, Width = 500 }, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto },
                combo, editable, new ListBox { ItemsSource = new[] { "a" } }, list, grid, tabs, modeTabs,
                new GroupBox { Header = "見出し", Content = "中身" }, new Expander { Header = "開閉", IsExpanded = true, Content = "中身" },
                menu, new StatusBar { Items = { new StatusBarItem { Content = "状態" } } }, new ProgressBar { Value = 50, Height = 10 },
                new GridSplitter { Width = 4 }, new Separator(), new Separator { Style = (Style)panel.Resources["Theme.VerticalSeparator"] },
                lcd, band,
            };
            foreach (FrameworkElement e in items)
            {
                panel.Children.Add(e);
            }

            panel.Measure(new Size(800, 4000));
            panel.Arrange(new Rect(0, 0, 800, 4000));
            panel.UpdateLayout();

            foreach (Control c in items.OfType<Control>())
            {
                c.ApplyTemplate();
                Assert.NotNull(c.Template);
            }

            // 一覧の項目（コンテナ）にもテンプレートが当たる
            Assert.NotNull(list.ItemContainerGenerator.ContainerFromIndex(0));
            Assert.NotNull(grid.ItemContainerGenerator.ContainerFromIndex(0));
        });

    // ---- モード切替タブの文字色（選ばれたタブの暗い文字色が画面の中身に引き継がれない） ----
    [Theory]
    [InlineData(0)] // 1つ目のタブが選ばれている
    [InlineData(1)] // 2つ目のタブが選ばれている
    public void モード切替タブ_見出しだけ暗い文字で中身は明るい文字(int selected)
        => Sta.Run(() =>
        {
            var panel = new StackPanel { Resources = LoadTheme() };
            TextElement.SetForeground(panel, ThemeBrushes.Text); // ウィンドウと同じく明るい文字色を付ける
            var tabs = new TabControl { Style = (Style)panel.Resources["Theme.ModeTabControl"] };
            var contents = new[] { new TextBlock { Text = "曲名" }, new TextBlock { Text = "音色" } };
            tabs.Items.Add(new TabItem { Header = "プレイヤー", Content = contents[0] });
            tabs.Items.Add(new TabItem { Header = "シンセ", Content = contents[1] });
            tabs.SelectedIndex = selected;
            panel.Children.Add(tabs);
            Layout(panel);

            // 画面の中身（選ばれたタブの内容）は明るい文字色
            Assert.Same(ThemeBrushes.Text, contents[selected].Foreground);

            // 見出し：選ばれたタブは水色の地に暗い文字、選ばれていないタブは明るい文字
            for (int i = 0; i < tabs.Items.Count; i++)
            {
                var item = (TabItem)tabs.Items[i];
                Assert.Same(i == selected ? ThemeBrushes.TextOnLight : ThemeBrushes.Text, HeaderText(item).Foreground);
                Assert.Same(ThemeBrushes.Text, item.Foreground);
            }
        });

    [Fact]
    public void 通常のタブ_選ばれたタブの中身は明るい文字()
        => Sta.Run(() =>
        {
            var panel = new StackPanel { Resources = LoadTheme() };
            TextElement.SetForeground(panel, ThemeBrushes.Text);
            var tabs = new TabControl();
            var content = new TextBlock { Text = "設定" };
            tabs.Items.Add(new TabItem { Header = "全般", Content = content });
            tabs.SelectedIndex = 0;
            panel.Children.Add(tabs);
            Layout(panel);
            Assert.Same(ThemeBrushes.Text, content.Foreground);
        });

    private static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(800, 600));
        element.Arrange(new Rect(0, 0, 800, 600));
        element.UpdateLayout();
    }

    // タブの見出しを表示している TextBlock（テンプレートの中）を探す
    private static TextBlock HeaderText(TabItem item)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(item);
        while (stack.Count > 0)
        {
            DependencyObject current = stack.Pop();
            if (current is TextBlock text && Equals(text.Text, item.Header))
            {
                return text;
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(current); i++)
            {
                stack.Push(VisualTreeHelper.GetChild(current, i));
            }
        }

        throw new InvalidOperationException("見出しの TextBlock が見つかりません。");
    }

    // ---- ThemeBrushes ----
    [Fact]
    public void ThemeBrushes_配色と同じ色で凍結済み()
        => Sta.Run(() =>
        {
            Assert.Equal(ThemeBrushes.ToColor(DawPalette.Background), ThemeBrushes.Background.Color);
            Assert.Equal(ThemeBrushes.ToColor(DawPalette.Accent), ThemeBrushes.Accent.Color);
            Assert.Equal(0x40, ThemeBrushes.AccentSoft.Color.A);
            Assert.True(ThemeBrushes.Text.IsFrozen);
            Assert.True(ThemeBrushes.Band.IsFrozen);
            Assert.Equal(2, ThemeBrushes.Band.GradientStops.Count);
            Pen pen = ThemeBrushes.CreatePen(DawPalette.Playhead, 2);
            Assert.True(pen.IsFrozen);
            Assert.Equal(2, pen.Thickness);
        });

    [Fact]
    public void ToColor_ARGBをそのまま移す()
        => Assert.Equal(Color.FromArgb(1, 2, 3, 4), ThemeBrushes.ToColor(new ThemeColor(1, 2, 3, 4)));

    // ---- TrackColorConverter ----
    [Fact]
    public void Converter_数でないときは透明()
        => Sta.Run(() =>
        {
            var conv = new TrackColorConverter();
            Assert.Same(Brushes.Transparent, conv.Convert(null, typeof(Brush), null, CultureInfo.InvariantCulture));
            Assert.Same(Brushes.Transparent, conv.Convert("1", typeof(Brush), null, CultureInfo.InvariantCulture));
        });

    [Theory]
    [InlineData(true, 1, 0)]   // 1 から数える：1 番は最初の色
    [InlineData(true, 13, 0)]  // 一周
    [InlineData(false, 0, 0)]  // 0 から数える
    [InlineData(false, 3, 3)]
    [InlineData(false, -1, 11)] // 負の数
    public void Converter_番号の色(bool oneBased, int value, int expectedIndex)
        => Sta.Run(() =>
        {
            var conv = new TrackColorConverter { OneBased = oneBased };
            var brush = (SolidColorBrush)conv.Convert(value, typeof(Brush), null, CultureInfo.InvariantCulture);
            Assert.Equal(ThemeBrushes.ToColor(TrackColors.ForIndex(expectedIndex)), brush.Color);
        });

    [Fact]
    public void Converter_濃さごとの色()
        => Sta.Run(() =>
        {
            ThemeColor c = TrackColors.ForIndex(2);
            Assert.Equal(ThemeBrushes.ToColor(c), Color(TrackColorShade.Base));
            Assert.Equal(ThemeBrushes.ToColor(TrackColors.Strip(c)), Color(TrackColorShade.Strip));
            Assert.Equal(ThemeBrushes.ToColor(TrackColors.Body(c)), Color(TrackColorShade.Body));
            Assert.Equal(ThemeBrushes.ToColor(TrackColors.TextOn(TrackColors.Strip(c))), Color(TrackColorShade.Text));

            static Color Color(TrackColorShade shade)
                => ((SolidColorBrush)new TrackColorConverter { OneBased = false, Shade = shade }
                    .Convert(2, typeof(Brush), null, CultureInfo.InvariantCulture)).Color;
        });

    [Fact]
    public void Converter_同じ色は同じブラシを使い回す()
        => Sta.Run(() => Assert.Same(TrackColorConverter.BrushFor(1, TrackColorShade.Base), TrackColorConverter.BrushFor(13, TrackColorShade.Base)));

    [Fact]
    public void Converter_戻す変換はできない()
        => Assert.Throws<NotSupportedException>(() => new TrackColorConverter().ConvertBack(null, typeof(int), null, CultureInfo.InvariantCulture));

    // ---- WindowTheme ----
    [Fact]
    public void Apply_nullは例外()
        => Assert.Throws<ArgumentNullException>(() => WindowTheme.Apply(null!));

    [Theory]
    [InlineData(false, false)] // 地も文字色も未指定 → 両方テーマの色
    [InlineData(true, false)]  // 地だけ指定 → 地はそのまま
    [InlineData(false, true)]  // 文字色だけ指定 → 文字色はそのまま
    [InlineData(true, true)]   // 両方指定 → 両方そのまま
    public void Apply_指定のない色だけテーマの色にする(bool hasBackground, bool hasForeground)
        => Sta.Run(() =>
        {
            var window = new Window();
            if (hasBackground)
            {
                window.Background = Brushes.Red;
            }

            if (hasForeground)
            {
                window.Foreground = Brushes.Blue;
            }

            WindowTheme.Apply(window); // 表示していないのでハンドルはなく、タイトルバーの処理は飛ばされる
            Assert.Same(hasBackground ? Brushes.Red : ThemeBrushes.Background, window.Background);
            Assert.Same(hasForeground ? Brushes.Blue : ThemeBrushes.Text, window.Foreground);
        });

    [Fact]
    public void Install_2回呼んでも問題ない()
        => Sta.Run(() =>
        {
            WindowTheme.Install();
            WindowTheme.Install();
        });
}
