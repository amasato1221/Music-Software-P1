using Avalonia.Interactivity;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Audio.Mixing;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>ステータスバーの音声処理の負荷と「バッファを大きく…」（Issue #189）の Mac 版の画面のテスト。docs/tests/共通基盤_テスト仕様書.md 3.31。</summary>
public class AudioLoadStatusTests
{
    [Fact]
    public void 負荷を測らない出力なら何も出さない() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Window.OnStatusTick();
        Assert.Equal("", f.Window.AudioLoadText.Text);
        Assert.False(f.Window.BufferAdviceButton.IsVisible);
    });

    [Fact]
    public void 負荷を出し_音切れで案内が出て_押すと設定を開く() => Ui.Run(() =>
    {
        using var f = new ShellFixture(prepare: rig => rig.Output.Load = new AudioLoadMeter(1000));
        AudioLoadMeter meter = f.Rig.Output.Load!;
        meter.Record(2, 480, 48000);   // 10 刻み中 2 → 20%
        f.Window.OnStatusTick();
        Assert.Equal("負荷 20%", f.Window.AudioLoadText.Text);
        Assert.False(f.Window.BufferAdviceButton.IsVisible);

        meter.Record(9, 480, 48000);
        meter.Record(12, 480, 48000);  // 間に合わない → 音切れ・高い負荷
        f.Window.OnStatusTick();
        Assert.Equal("負荷 105%", f.Window.AudioLoadText.Text);
        Assert.True(f.Window.BufferAdviceButton.IsVisible);
        Assert.Equal(ShellViewModel.DropoutMessage, f.Shell.StatusMessage);

        f.Window.BufferAdviceButton.RaiseEvent(new RoutedEventArgs(global::Avalonia.Controls.Button.ClickEvent));
        ShellFixture.Click(f.Dialog<SettingsWindow>(), "CancelButton");
        Assert.False(f.Window.BufferAdviceButton.IsVisible);
    });
}
