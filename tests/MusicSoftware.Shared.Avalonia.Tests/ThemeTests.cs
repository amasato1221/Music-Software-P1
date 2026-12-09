using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>配色・トラック色のテスト。</summary>
public class ThemeTests
{
    [Fact]
    public void ToColorとCreateは同じ色になる()
    {
        var c = new ThemeColor(0x80, 1, 2, 3);
        Assert.Equal(Color.FromArgb(0x80, 1, 2, 3), ThemeBrushes.ToColor(c));
        Assert.Equal(Color.FromArgb(0x80, 1, 2, 3), ThemeBrushes.Create(c).Color);
    }

    [Fact]
    public void CreatePenは太さと端の形を持つ()
    {
        ImmutablePen pen = ThemeBrushes.CreatePen(DawPalette.Accent, 2.5, PenLineCap.Round);
        Assert.Equal(2.5, pen.Thickness);
        Assert.Equal(PenLineCap.Round, pen.LineCap);
        Assert.Equal(PenLineCap.Flat, ThemeBrushes.CreatePen(DawPalette.Accent, 1).LineCap);
    }

    [Fact]
    public void 主な色はDawPaletteと同じ()
    {
        Assert.Equal(ThemeBrushes.ToColor(DawPalette.Accent), ThemeBrushes.Accent.Color);
        Assert.Equal(ThemeBrushes.ToColor(DawPalette.TextDim), ThemeBrushes.TextDim.Color);
        Assert.Equal(0x40, ThemeBrushes.AccentSoft.Color.A);
        Assert.Equal(0xA0, ThemeBrushes.Overlay.Color.A);
        var band = Assert.IsAssignableFrom<IGradientBrush>(ThemeBrushes.Band);
        Assert.Equal(2, band.GradientStops.Count);
    }

    [Fact]
    public void 番号でないときは透明()
    {
        var converter = new TrackColorConverter();
        Assert.Same(Brushes.Transparent, converter.Convert("1", typeof(IBrush), null, CultureInfo.InvariantCulture));
        Assert.Same(Brushes.Transparent, converter.Convert(null, typeof(IBrush), null, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(true, 1, 0)]
    [InlineData(false, 1, 1)]
    public void 一から数えるかで色が変わる(bool oneBased, int number, int index)
    {
        var converter = new TrackColorConverter { OneBased = oneBased, Shade = TrackColorShade.Body };
        object result = converter.Convert(number, typeof(IBrush), null, CultureInfo.InvariantCulture);
        Assert.Same(TrackColorConverter.BrushFor(index, TrackColorShade.Body), result);
    }

    [Fact]
    public void 色の数を超える番号と負の番号は回す()
    {
        int count = TrackColors.Count;
        Assert.Same(TrackColorConverter.BrushFor(0, TrackColorShade.Base), TrackColorConverter.BrushFor(count, TrackColorShade.Base));
        Assert.Same(TrackColorConverter.BrushFor(count - 1, TrackColorShade.Strip), TrackColorConverter.BrushFor(-1, TrackColorShade.Strip));
    }

    [Fact]
    public void 濃さごとに色が違う()
    {
        var colors = Enum.GetValues<TrackColorShade>()
            .Select(s => ((ISolidColorBrush)TrackColorConverter.BrushFor(0, s)).Color)
            .ToList();
        Assert.Equal(ThemeBrushes.ToColor(TrackColors.ForIndex(0)), colors[0]);
        Assert.Equal(ThemeBrushes.ToColor(TrackColors.Strip(TrackColors.ForIndex(0))), colors[1]);
        Assert.Equal(ThemeBrushes.ToColor(TrackColors.Body(TrackColors.ForIndex(0))), colors[2]);
        Assert.Equal(ThemeBrushes.ToColor(TrackColors.TextOn(TrackColors.Strip(TrackColors.ForIndex(0)))), colors[3]);
    }

    [Fact]
    public void 逆変換はできない() =>
        Assert.Throws<NotSupportedException>(() => new TrackColorConverter().ConvertBack(null, typeof(int), null, CultureInfo.InvariantCulture));
}

/// <summary>配色のスタイル（Classes）を付けた部品を描けるか。</summary>
public class ThemeStyleTests
{
    [Fact]
    public void 名前付きスタイルの部品を描ける() => Ui.Run(() =>
    {
        var panel = new global::Avalonia.Controls.StackPanel();
        void Add(global::Avalonia.Controls.Control c, params string[] classes)
        {
            c.Classes.AddRange(classes);
            panel.Children.Add(c);
        }

        Add(new global::Avalonia.Controls.Button { Content = "通常" });
        Add(new global::Avalonia.Controls.Button { Content = "▶" }, "transport");
        Add(new global::Avalonia.Controls.Primitives.ToggleButton { Content = "●", IsChecked = true }, "transport", "record");
        Add(new global::Avalonia.Controls.Primitives.ToggleButton { Content = "M", IsChecked = true }, "small", "mute");
        Add(new global::Avalonia.Controls.Primitives.ToggleButton { Content = "S", IsChecked = true }, "small", "solo");
        Add(new global::Avalonia.Controls.RadioButton { Content = "選択", IsChecked = true }, "segment");
        Add(new global::Avalonia.Controls.Border { Child = new global::Avalonia.Controls.TextBlock { Text = "01:23" } }, "lcd");
        Add(new global::Avalonia.Controls.Border(), "toolbarBand");
        Add(new global::Avalonia.Controls.Border(), "panel");
        Add(new global::Avalonia.Controls.TextBlock { Text = "補足" }, "dim");
        Add(new global::Avalonia.Controls.TextBlock { Text = "エラー" }, "error");
        Add(new global::Avalonia.Controls.Separator(), "vertical");
        Add(new global::Avalonia.Controls.GroupBox { Header = "見出し", Content = new global::Avalonia.Controls.TextBlock { Text = "中身" } });
        using var w = new TestWindow(panel, 300, 800);
        w.Render();

        var transport = (global::Avalonia.Controls.Button)panel.Children[1];
        Assert.Equal(30, transport.Height);
        var small = (global::Avalonia.Controls.Primitives.ToggleButton)panel.Children[3];
        Assert.Equal(22, small.Width);
    });
}
