using Avalonia.Controls;
using MusicSoftware.Shared.Avalonia.Controls;
using GroupBox = Avalonia.Controls.GroupBox;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>切替パネルのテスト。</summary>
public class SectionPagerTests
{
    private static Border Section(double width, string? title = null)
    {
        var border = new Border { Width = width, Height = 40 };
        if (title is not null)
        {
            SectionPager.SetTitle(border, title);
        }

        return border;
    }

    [Fact]
    public void 名前はTitle_見出し_番号の順に使う() => Ui.Run(() =>
    {
        Assert.Equal("音色", SectionPager.TitleOf(Section(10, "音色"), 0));
        Assert.Equal("エンベロープ", SectionPager.TitleOf(new GroupBox { Header = "エンベロープ" }, 1));
        Assert.Equal("項目3", SectionPager.TitleOf(new GroupBox { Header = 123 }, 2));
        Assert.Equal("項目4", SectionPager.TitleOf(Section(10), 3));
        Assert.Equal("項目5", SectionPager.TitleOf(Section(10, string.Empty), 4));
        Assert.Null(SectionPager.GetTitle(Section(10)));
    });

    [Fact]
    public void 横幅に収まるときは切替ボタンを出さない() => Ui.Run(() =>
    {
        var pager = new SectionPager();
        pager.Sections.Add(Section(100, "A"));
        pager.Sections.Add(Section(100, "B"));
        using var w = new TestWindow(pager, 600, 200);
        Assert.Equal(1, pager.PageCount);
        Assert.False(pager.IsSwitcherVisible);
        w.Render();
    });

    [Fact]
    public void 収まらないときはページに分けボタンで切り替える() => Ui.Run(() =>
    {
        var pager = new SectionPager();
        pager.Sections.Add(Section(200, "A"));
        pager.Sections.Add(Section(200, "B"));
        pager.Sections.Add(Section(200, "C"));
        using var w = new TestWindow(pager, 300, 200);
        Assert.Equal(3, pager.PageCount);
        Assert.True(pager.IsSwitcherVisible);
        Assert.Equal(new[] { "1. A", "2. B", "3. C" }, pager.PageButtons.Select(b => (string)b.Content!));
        Assert.Equal(0, pager.CurrentPage);
        Assert.True(pager.Sections[0].IsHitTestVisible);
        Assert.False(pager.Sections[1].IsHitTestVisible);

        pager.PageButtons[1].IsChecked = true;
        TestWindow.Flush();
        Assert.Equal(1, pager.CurrentPage);
        w.Render();

        pager.ShowPage(2);
        TestWindow.Flush();
        Assert.Equal(2, pager.CurrentPage);
        Assert.True(pager.PageButtons[2].IsChecked);
        pager.ShowPage(2); // 同じページ
        pager.ShowPage(99); // 範囲外は最後のページ
        Assert.Equal(2, pager.CurrentPage);

        // 広げると 1 ページに戻り、表示していたセクションのページのまま
        w.Window.Width = 800;
        TestWindow.Flush();
        Assert.Equal(1, pager.PageCount);
        Assert.Equal(0, pager.CurrentPage);
    });

    [Fact]
    public void 一つで横幅を超えるセクションは折り返す() => Ui.Run(() =>
    {
        var wide = new TextBlock { Text = string.Concat(Enumerable.Repeat("とても長い説明 ", 40)), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };
        var pager = new SectionPager();
        pager.Sections.Add(wide);
        using var w = new TestWindow(pager, 300, 400);
        Assert.True(wide.Bounds.Width <= 300);
        w.Render();
    });

    [Fact]
    public void あとからセクションを足せる() => Ui.Run(() =>
    {
        var pager = new SectionPager();
        using var w = new TestWindow(pager);
        pager.Sections.Add(Section(100, "A"));
        TestWindow.Flush();
        Assert.Equal(1, pager.PageCount);
        Assert.True(pager.Sections[0].IsHitTestVisible);
        w.Render();

        // 全部外すとページもなくなる
        pager.Sections.Clear();
        TestWindow.Flush();
        Assert.Equal(0, pager.PageCount);
        Assert.False(pager.IsSwitcherVisible);
    });

    [Fact]
    public void 横幅の制限がない場所でも並べる() => Ui.Run(() =>
    {
        var pager = new SectionPager();
        pager.Sections.Add(Section(100, "A"));
        pager.Sections.Add(Section(100, "B"));
        var row = new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal };
        row.Children.Add(pager);
        using var w = new TestWindow(row, 150, 100);
        Assert.Equal(1, pager.PageCount);
        Assert.True(pager.Bounds.Width >= 200);
    });

    [Fact]
    public void セクションがないときも動く() => Ui.Run(() =>
    {
        var pager = new SectionPager();
        using var w = new TestWindow(pager);
        Assert.Equal(0, pager.CurrentPage);
        w.Render();
    });
}
