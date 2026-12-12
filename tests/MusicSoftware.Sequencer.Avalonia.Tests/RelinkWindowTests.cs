using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>ファイルの探し直し（D-12、Issue #109）の画面とシーケンサー画面からの出し方のテスト。</summary>
public class RelinkWindowTests
{
    private static SequencerViewModel VmWithMissingClip()
    {
        SequencerViewModel vm = TestVm.Create();
        var audio = new SequencerTrack { Name = "音声", Kind = TrackKind.Audio };
        audio.Clips.Add(new AudioClipRegion(@"C:\元\ない.wav", 0, 1));
        vm.Document.Project.Tracks.Add(audio);
        return vm;
    }

    private static ClipRelinkViewModel Dialog(SequencerViewModel vm) =>
        new(vm.Document.Project, new[] { @"C:\元\ない.wav" }, _ => null);

    [Fact]
    public void 一覧を出し_反映でtrue_キャンセルでfalse() => Ui.Run(() =>
    {
        SequencerViewModel vm = VmWithMissingClip();
        var owner = new Window();
        owner.Show();

        ClipRelinkViewModel dialog = Dialog(vm);
        var ok = new RelinkWindow(dialog);
        Task<bool> okResult = ok.ShowDialog<bool>(owner);
        TestWindow.Flush();
        Assert.Single((IEnumerable<object>)ok.FindControl<ItemsControl>("ItemsList")!.ItemsSource!);
        Assert.False(ok.FindControl<Button>("OkButton")!.IsEnabled);
        dialog.Items[0].NewPath = "/新/ない.wav";
        ok.FindControl<Button>("OkButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        Assert.True(okResult.Result);

        var cancel = new RelinkWindow(Dialog(vm));
        Task<bool> cancelResult = cancel.ShowDialog<bool>(owner);
        TestWindow.Flush();
        cancel.FindControl<Button>("CancelButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        Assert.False(cancelResult.Result);

        Assert.Throws<ArgumentNullException>(() => new RelinkWindow(null!));
        Assert.NotNull(new RelinkWindow());
        owner.Close();
        vm.Dispose();
    });

    [Fact]
    public void シーケンサー画面から探し直し画面を出す() => Ui.Run(() =>
    {
        SequencerViewModel vm = VmWithMissingClip();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        RelinkWindow? shown = null;
        view.ShowRelink = d =>
        {
            shown = d;
            return Task.FromResult(false);
        };

        Assert.False(vm.RelinkFiles());
        Assert.NotNull(shown);
        Assert.IsType<ClipRelinkViewModel>(shown!.DataContext);
        vm.Dispose();
    });

    [Fact]
    public void 既定の探し直し画面の出し方() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var loose = new SequencerView(vm);
        Assert.False(loose.ShowRelink(new RelinkWindow()).Result);

        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        var dialog = new RelinkWindow();
        Task<bool> result = view.ShowRelink(dialog);
        TestWindow.Flush();
        dialog.Close(true);
        TestWindow.Flush();
        Assert.True(result.Result);
        vm.Dispose();
    });
}
