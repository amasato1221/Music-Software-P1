using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>
/// 画面へのファイルのドラッグ＆ドロップ（FileDrop、WPF 版）のテスト。
/// WPF のドラッグの知らせ（DragEventArgs）はテストから作れないため、判定と取り出しを確かめ、落とす操作は手動テストで確かめる。
/// </summary>
public class FileDropTests
{
    [Fact]
    public void ファイルのドラッグだけを受け付けて場所を取り出す() => Sta.Run(() =>
    {
        var files = new DataObject(DataFormats.FileDrop, new[] { @"C:\a.wav", @"C:\b.msproj" });
        var text = new DataObject(DataFormats.Text, "文字");
        Assert.Equal(DragDropEffects.Copy, FileDrop.EffectsFor(files));
        Assert.Equal(DragDropEffects.None, FileDrop.EffectsFor(text));
        Assert.Equal([@"C:\a.wav", @"C:\b.msproj"], FileDrop.GetPaths(files));
        Assert.Empty(FileDrop.GetPaths(text));
        Assert.Throws<ArgumentNullException>(() => FileDrop.EffectsFor(null!));
        Assert.Throws<ArgumentNullException>(() => FileDrop.GetPaths(null!));
    });

    [Fact]
    public void つなぐとドロップを受け付ける() => Sta.Run(() =>
    {
        var border = new Border();
        FileDrop.Attach(border, _ => { });
        Assert.True(border.AllowDrop);
        Assert.Throws<ArgumentNullException>(() => FileDrop.Attach(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => FileDrop.Attach(border, null!));
    });
}
