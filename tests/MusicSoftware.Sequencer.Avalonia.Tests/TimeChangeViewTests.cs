using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using static MusicSoftware.Sequencer.ViewModels.ArrangeViewModel;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>テンポ・拍子の変化（D-14、Issue #164）の画面と、ルーラーの印・操作の Mac 版のテスト。</summary>
public class TimeChangeViewTests
{
    // ピアノロールは 0.1 ピクセル/tick、鍵盤の幅 56 なので tick 1920 は x=248
    private const double RollBar2 = 56 + 192;

    private static T Find<T>(Window w, string name)
        where T : Control => w.FindControl<T>(name)!;

    [Fact]
    public void ダイアログ_今の値を出し_OKで書き戻す_正しくなければ閉じない() => Ui.Run(() =>
    {
        var owner = new Window();
        owner.Show();
        var dialog = new TimeChangeDialogViewModel { BarIndex = 2, ChangeTempo = true, Bpm = 90, ChangeMeter = false, Numerator = 3, Denominator = 4 };
        var window = new TimeChangeWindow(dialog);
        Task<bool> result = window.ShowDialog<bool>(owner);
        TestWindow.Flush();
        Assert.Equal("3 小節目からのテンポ・拍子", Find<TextBlock>(window, "TitleText").Text);
        Assert.True(Find<CheckBox>(window, "TempoCheck").IsEnabled);
        Assert.Equal("90", Find<TextBox>(window, "BpmBox").Text);
        Assert.Equal("3", Find<TextBox>(window, "NumeratorBox").Text);
        Assert.Equal(4, Find<ComboBox>(window, "DenominatorBox").SelectedItem);

        // 正しくない入力は説明を出して閉じない
        Find<TextBox>(window, "BpmBox").Text = "abc";
        Find<Button>(window, "OkButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        Assert.False(result.IsCompleted);
        Assert.Contains("テンポは", Find<TextBlock>(window, "NoteText").Text);

        Find<TextBox>(window, "BpmBox").Text = "100.5";
        Find<CheckBox>(window, "MeterCheck").IsChecked = true;
        Find<TextBox>(window, "NumeratorBox").Text = "x";
        Assert.False(window.Commit());
        Find<TextBox>(window, "NumeratorBox").Text = "5";
        Find<ComboBox>(window, "DenominatorBox").SelectedItem = 8;
        Find<Button>(window, "OkButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        Assert.True(result.Result);
        Assert.Equal((true, 100.5, true, 5, 8), (dialog.ChangeTempo, dialog.Bpm, dialog.ChangeMeter, dialog.Numerator, dialog.Denominator));

        // 分母が選ばれていなければ 4
        var none = new TimeChangeWindow(new TimeChangeDialogViewModel { BarIndex = 1 });
        none.FindControl<ComboBox>("DenominatorBox")!.SelectedItem = null;
        Assert.True(none.Commit());

        owner.Close();
    });

    [Fact]
    public void ダイアログ_1小節目は変えるかどうかを選べない_キャンセルはfalse() => Ui.Run(() =>
    {
        var owner = new Window();
        owner.Show();
        var window = new TimeChangeWindow(new TimeChangeDialogViewModel { BarIndex = 0, ChangeTempo = true, ChangeMeter = true });
        Task<bool> result = window.ShowDialog<bool>(owner);
        TestWindow.Flush();
        Assert.False(Find<CheckBox>(window, "TempoCheck").IsEnabled);
        Assert.False(Find<CheckBox>(window, "MeterCheck").IsEnabled);
        Assert.Contains("曲の最初", Find<TextBlock>(window, "NoteText").Text);
        Find<Button>(window, "CancelButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        Assert.False(result.Result);
        Assert.Throws<ArgumentNullException>(() => new TimeChangeWindow(null!));
        Assert.NotNull(new TimeChangeWindow());
        owner.Close();
    });

    [Fact]
    public void シーケンサー画面からダイアログを出す_既定の出し方() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var loose = new SequencerView(vm);
        Assert.False(loose.ShowTimeChange(new TimeChangeWindow()).Result);

        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        TimeChangeWindow? shown = null;
        view.ShowTimeChange = d =>
        {
            shown = d;
            return Task.FromResult(false);
        };
        Assert.False(vm.EditTimeChangesAt(1920));
        Assert.NotNull(shown);

        var dialog = new TimeChangeWindow();
        view.ShowTimeChange = d => TopLevel.GetTopLevel(view) is Window owner ? d.ShowDialog<bool>(owner) : Task.FromResult(false);
        Task<bool> result = view.ShowTimeChange(dialog);
        TestWindow.Flush();
        dialog.Close(true);
        TestWindow.Flush();
        Assert.True(result.Result);
        vm.Dispose();
    });

    [Fact]
    public void ピアノロールのルーラー_印を描き_右クリックでメニュー_ダブルクリックでダイアログ() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.Document.Project.TempoChanges.Add(new TempoChange(1920, 90));
        vm.Document.Project.MeterChanges.Add(new MeterChange(1, 3, 4));
        var opened = new List<long>();
        vm.TimeChangeDialogHandler = d =>
        {
            opened.Add(d.BarIndex);
            return false;
        };
        var roll = new PianoRollControl { DataContext = vm };
        using (var w = new TestWindow(roll))
        {
            w.Render();
            w.Down(RollBar2 + 5, 10, MouseButton.Right);
            w.Up(RollBar2 + 5, 10, MouseButton.Right);
            ContextMenu menu = Assert.IsType<ContextMenu>(roll.LastContextMenu);
            var items = Assert.IsAssignableFrom<IReadOnlyList<Control>>(menu.ItemsSource);
            Assert.Equal("この小節のテンポ・拍子を変える…", Assert.IsType<MenuItem>(items[0]).Header);
            Assert.True(Assert.IsType<MenuItem>(items[1]).IsEnabled);
            menu.Close();

            w.Down(RollBar2 + 5, 10);
            w.Up(RollBar2 + 5, 10);
            w.Down(RollBar2 + 5, 10);
            w.Up(RollBar2 + 5, 10);
            Assert.Equal(new[] { 1L }, opened);
        }

        vm.Dispose();
    });

    [Fact]
    public void アレンジのルーラー_印を描き_右クリックとダブルクリックで編集する_ほかの右クリックは何もしない() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.Document.Project.TempoChanges.Add(new TempoChange(1920, 90));
        var opened = new List<long>();
        vm.TimeChangeDialogHandler = d =>
        {
            opened.Add(d.BarIndex);
            return false;
        };
        var control = new ArrangeControl { DataContext = vm };
        using (var w = new TestWindow(control))
        {
            w.Render();
            double x = HeaderWidth + 5;
            w.Down(x, 10, MouseButton.Right);
            w.Up(x, 10, MouseButton.Right);
            w.Down(x, 10);
            w.Up(x, 10);
            w.Down(x, 10);
            w.Up(x, 10);
            Assert.Equal(new[] { 0L }, opened);

            // 行の上の右クリックは何もしない
            w.Down(x, RulerHeight + ChordLaneHeight + 20, MouseButton.Right);
            w.Up(x, RulerHeight + ChordLaneHeight + 20, MouseButton.Right);
            Assert.Single(opened);
        }

        vm.Dispose();
    });

    [Fact]
    public void 音声トラックの欄とオートメーションも拍子の変化点で描ける() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.Document.Project.MeterChanges.Add(new MeterChange(1, 3, 4));
        vm.Document.Project.TempoChanges.Add(new TempoChange(1920, 90));
        using (var w = new TestWindow(new AudioClipLaneControl { DataContext = vm }))
        {
            w.Render();
        }

        using (var w = new TestWindow(new AutomationLanesControl { DataContext = vm }))
        {
            w.Render();
        }

        vm.Dispose();
    });
}
