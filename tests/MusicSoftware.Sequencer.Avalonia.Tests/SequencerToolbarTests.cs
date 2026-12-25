using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Controls.Primitives;
using MusicSoftware.Sequencer.Avalonia;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>
/// シーケンサー上部の帯の整理（Issue #128）の画面テスト。
/// 帯は2段（再生・録音／表示切替・ツール・グリッド）、ファイル・編集はまとめボタン、
/// コード・キー・番号で入力・伴奏は右の入力補助パネルに置く。
/// </summary>
public sealed class SequencerToolbarTests
{
    // ボタンを押したときと同じく項目の一覧を開き（開くと画面のデータとつながる）、各項目のコマンドを読んでから閉じる
    private static object?[] OpenCommands(Button button, TestWindow w)
    {
        var flyout = (MenuFlyout)button.Flyout!;
        flyout.ShowAt(button);
        w.Render();
        Assert.True(flyout.IsOpen);
        object?[] commands = flyout.Items.OfType<MenuItem>().Select(i => (object?)i.Command).ToArray();
        flyout.Hide();
        w.Render();
        Assert.False(flyout.IsOpen);
        return commands;
    }

    [Fact]
    public void ファイルのまとめボタンに保存や書き出しの項目をまとめ_機能ツアーの書き出しの案内先にする() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1280, 720);
        w.Render();

        Button file = view.FindControl<Button>("FileMenuButton")!;
        Assert.Equal(
            new object?[] { vm.NewCommand, vm.OpenCommand, vm.SaveCommand, vm.SaveAsCommand, vm.CollectAndSaveCommand, vm.RelinkFilesCommand, vm.ImportMidiCommand, vm.ExportMidiCommand, vm.ImportMusicXmlCommand, vm.ExportMusicXmlCommand, vm.ExportAudioCommand },
            OpenCommands(file, w));
        Assert.Equal("sequencer.export", MusicSoftware.Shared.Avalonia.Controls.CoachMark.GetId(file));
    });

    [Fact]
    public void 編集のまとめボタンに切り取りからクオンタイズまでをまとめる() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1280, 720);
        w.Render();

        Assert.Equal(
            new object?[] { vm.CutCommand, vm.CopyCommand, vm.DuplicateCommand, vm.PasteCommand, vm.SelectAllCommand, vm.DeleteCommand, vm.QuantizeCommand, null }, // 最後は「小節」の子メニュー（Issue #163）
            OpenCommands(view.FindControl<Button>("EditMenuButton")!, w));
    });

    [Fact]
    public void 小さめの画面でも上の帯は2段で_打ち込み欄を広く取る() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1280, 720);
        w.Render();

        // 1段は約 34px。2段に収まっていれば帯は 3段分（約 100px）より低い。
        // 失敗したときに原因の段が分かるよう、各段の部品の幅の合計と使える幅を書き出す
        string widths = string.Join("、", new[] { "TransportBar", "ViewBar" }.Select(name =>
        {
            WrapPanel row = view.FindControl<WrapPanel>(name)!;
            return $"{name}: 部品の幅の合計 {row.Children.Where(c => c.IsVisible).Sum(c => c.DesiredSize.Width):0}／使える幅 {row.Bounds.Width:0}";
        }));
        double toolbarHeight = view.FindControl<Border>("MainToolbar")!.Bounds.Height;
        Assert.True(toolbarHeight < 100, $"帯の高さ {toolbarHeight:0}（{widths}）");
        // 入力補助パネルは初期は閉じていて、右端のつまみだけを出す
        Assert.False(view.FindControl<Border>("AssistPanel")!.IsVisible);
        Assert.True(view.FindControl<ToggleButton>("AssistPanelToggle")!.IsVisible);
        // 整理前は 1280×720 で打ち込み欄の高さが 76px しかなかった。窓の高さの4割以上を取れること
        Assert.True(view.FindControl<Control>("Roll")!.Bounds.Height >= 720 * 0.4);
    });

    [Fact]
    public void 右端のつまみで入力補助パネルを開閉し_コードと番号入力と伴奏をその中に置く() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1280, 720);
        w.Render();
        double closedWidth = view.FindControl<Control>("Roll")!.Bounds.Width;
        ToggleButton toggle = view.FindControl<ToggleButton>("AssistPanelToggle")!;
        Border panel = view.FindControl<Border>("AssistPanel")!;

        toggle.IsChecked = true;
        w.Render();
        Assert.True(vm.IsAssistPanelOpen);
        Assert.True(panel.IsVisible);
        Assert.True(view.FindControl<Control>("Roll")!.Bounds.Width < closedWidth);
        foreach (string name in new[] { "ChordBar", "NoteNumberBar", "AccompanimentPanel" })
        {
            Control part = view.FindControl<Control>(name)!;
            Assert.True(part.IsEffectivelyVisible, name);
            Assert.Contains(panel, part.GetLogicalAncestors());
        }

        toggle.IsChecked = false;
        w.Render();
        Assert.False(vm.IsAssistPanelOpen);
        Assert.False(panel.IsVisible);
        Assert.Equal(closedWidth, view.FindControl<Control>("Roll")!.Bounds.Width);
    });
}
