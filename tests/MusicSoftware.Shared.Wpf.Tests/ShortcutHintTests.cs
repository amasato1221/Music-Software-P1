using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>ツールチップ・メニューのキー表示の添付プロパティ（ShortcutHint、Issue #182、WPF 版）のテスト。</summary>
public class ShortcutHintTests
{
    private static readonly object Gate = new();

    private static ShortcutBindings NewBindings() =>
        new(ShortcutCatalog.Create(new[] { ("player", "プレイヤー"), ("sequencer", "シーケンサー") }));

    // 表記元を差し替えて動かす（静的な表記元を使うので、ほかのテストと重ならないように順に動かす）
    private static void WithSource(Action<ShortcutHints, ShortcutBindings> test) => Sta.Run(() =>
    {
        lock (Gate)
        {
            ShortcutHints old = ShortcutHint.Source;
            var hints = new ShortcutHints();
            ShortcutBindings bindings = NewBindings();
            hints.Update(bindings);
            ShortcutHint.Source = hints;
            try
            {
                test(hints, bindings);
            }
            finally
            {
                ShortcutHint.Source = old;
            }
        }
    });

    [Fact]
    public void ツールチップに今のキーを添える_表示中なら割り当ての変更に追従する() => WithSource((hints, bindings) =>
    {
        var button = new Button();
        ShortcutHint.SetText(button, "再生・停止");
        ShortcutHint.SetCommands(button, "Sequencer.PlayStop");
        Assert.Equal("再生・停止（Space）", button.ToolTip);
        Assert.Equal("再生・停止", ShortcutHint.GetText(button));
        Assert.Equal("Sequencer.PlayStop", ShortcutHint.GetCommands(button));

        // 表示された（Loaded）ら変更を受ける。Loaded・Unloaded は WPF が後から送るので、ここでは直接送る
        bindings.SetKeys("Sequencer.PlayStop", new[] { new KeyChord("Return") });
        hints.Update(bindings);
        Assert.Equal("再生・停止（Space）", button.ToolTip);
        button.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        Assert.Equal("再生・停止（Enter）", button.ToolTip);
        bindings.SetKeys("Sequencer.PlayStop", new[] { new KeyChord("P", Ctrl: true) });
        hints.Update(bindings);
        Assert.Equal("再生・停止（Ctrl+P）", button.ToolTip);

        // 画面から外すと変更を受けず、戻すと作り直す
        button.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        bindings.SetKeys("Sequencer.PlayStop", new[] { new KeyChord("F5") });
        hints.Update(bindings);
        Assert.Equal("再生・停止（Ctrl+P）", button.ToolTip);
        button.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        Assert.Equal("再生・停止（F5）", button.ToolTip);
    });

    [Fact]
    public void 複数のコマンドは斜線で並べる_コマンドを書かなければ変えない() => WithSource((_, _) =>
    {
        var button = new Button();
        ShortcutHint.SetText(button, "元の表示に戻る");
        ShortcutHint.SetCommands(button, "Sequencer.FullScreen,Sequencer.ClearSelection");
        Assert.Equal("元の表示に戻る（F11／Esc）", button.ToolTip);

        var plain = new Button { ToolTip = "元のまま" };
        ShortcutHint.SetText(plain, "説明だけ");
        Assert.Equal("元のまま", plain.ToolTip);
    });

    [Fact]
    public void メニューのキーを今の割り当てにする_メニュー以外は何もしない() => WithSource((hints, bindings) =>
    {
        var item = new MenuItem();
        ShortcutHint.SetGesture(item, "Sequencer.Copy");
        Assert.Equal("Ctrl+C", item.InputGestureText);
        Assert.Equal("Sequencer.Copy", ShortcutHint.GetGesture(item));

        var none = new MenuItem { InputGestureText = "古い" };
        ShortcutHint.SetGesture(none, "App.KeyAssign");
        Assert.Equal(string.Empty, none.InputGestureText);

        var button = new Button();
        ShortcutHint.SetGesture(button, "Sequencer.Copy");
        Assert.Null(button.ToolTip);

        // DependencyObject だが FrameworkElement でないものは無視する
        var run = new System.Windows.Documents.Run();
        ShortcutHint.SetCommands(run, "Sequencer.Copy");
        Assert.Equal("Sequencer.Copy", ShortcutHint.GetCommands(run));
    });
}
