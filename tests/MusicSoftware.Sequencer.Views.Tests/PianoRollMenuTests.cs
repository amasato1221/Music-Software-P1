using System.Windows.Controls;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.Views.Controls;

namespace MusicSoftware.Sequencer.Views.Tests;

/// <summary>ピアノロールの右クリックメニューを WPF の項目にするテスト（Issue #167）。WPF は STA スレッドで動かす。</summary>
public class PianoRollMenuTests
{
    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }

    [Fact]
    public void メニューの形から項目を作る_子_区切り_選べない_キーの表示_押したとき() => RunSta(() =>
    {
        int clicked = 0;
        var child = new PianoRollMenuItem("子", null, () => clicked++, Array.Empty<PianoRollMenuItem>());
        var entries = new[]
        {
            new PianoRollMenuItem("親", null, null, new[] { child }),
            PianoRollMenuItem.Separator,
            new PianoRollMenuItem("だめ", "Ctrl+D", () => clicked += 10, Array.Empty<PianoRollMenuItem>(), IsEnabled: false),
        };

        IReadOnlyList<object> items = PianoRollControl.ToMenuItems(entries);

        var parent = Assert.IsType<MenuItem>(items[0]);
        Assert.Equal("親", parent.Header);
        Assert.Equal(string.Empty, parent.InputGestureText);
        Assert.IsType<Separator>(items[1]);
        var disabled = Assert.IsType<MenuItem>(items[2]);
        Assert.False(disabled.IsEnabled);
        Assert.Equal("Ctrl+D", disabled.InputGestureText);
        var childItem = Assert.IsType<MenuItem>(Assert.Single(parent.Items));
        childItem.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(1, clicked);
    });

    [Fact]
    public void ViewModelがなければボタンの処理は何もしない() => RunSta(() =>
    {
        var roll = new PianoRollControl();
        roll.ZoomIn();
        roll.ZoomOut();
        roll.ShowAll();
    });
}
