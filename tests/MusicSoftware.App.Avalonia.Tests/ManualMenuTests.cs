using Avalonia.Controls;
using MusicSoftware.Core.Help;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>「ヘルプ → 説明書（PDF）」（Mac 版の画面。docs/tests/説明書_テスト仕様書.md 3 章）。</summary>
public class ManualMenuTests
{
    [Fact]
    public void ヘルプに説明書の項目がある_使い方の次() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MenuItem help = f.Window.MainMenu.Items.OfType<MenuItem>().Last();
        var items = help.Items.OfType<MenuItem>().Select(m => m.Header as string).ToList();
        int guide = items.IndexOf("使い方(_G)…");
        Assert.Equal("説明書（PDF）(_M)…", items[guide + 1]);
        Assert.Same(f.Window.ManualMenuItem, help.Items.OfType<MenuItem>().ElementAt(guide + 1));
        Assert.Same(f.Shell.OpenManualCommand, f.Window.ManualMenuItem.Command);
        Assert.NotNull(ToolTip.GetTip(f.Window.ManualMenuItem));
    });

    [Fact]
    public void 押すと説明書を開く_同梱されていなければリリースのページを案内する() => Ui.Run(() =>
    {
        // テストのフォルダには説明書（Manual/UserManual.pdf）がない（リリースのときだけ入る）
        Assert.False(File.Exists(UserManual.PathIn(AppContext.BaseDirectory)));
        using var f = new ShellFixture();
        f.Window.ManualMenuItem.Command!.Execute(null);
        Ui.Flush();
        MessageWindow message = Assert.Single(f.Window.OwnedWindows.OfType<MessageWindow>());
        Assert.Equal(UserManual.Title, message.Title);
        Assert.Equal(MessageKind.Information, message.Kind);
        ShellFixture.Click(message, "OK");
        Assert.Empty(f.Window.OwnedWindows);
    });
}
