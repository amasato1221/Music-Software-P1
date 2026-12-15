using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.Core.Platform;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>書き出しダイアログ（D-08）のテスト。</summary>
public class ExportWindowTests
{
    private static ExportDialogViewModel Dialog(string? format, bool mp3Available) =>
        new(new SequencerSettings { ExportFormat = format }, mp3Available, 2);

    [Fact]
    public void MP3に変換できなければ形式に出さない()
    {
        ExportDialogViewModel vm = Dialog(null, true);
        Assert.Contains(ExportWindow.FormatsFor(vm.Formats, true), f => f.Value == AudioFormat.Mp3);
        IReadOnlyList<Choice<AudioFormat>> noMp3 = ExportWindow.FormatsFor(vm.Formats, false);
        Assert.DoesNotContain(noMp3, f => f.Value == AudioFormat.Mp3);
        Assert.Equal(vm.Formats.Count - 1, noMp3.Count);
        Assert.Throws<ArgumentNullException>(() => ExportWindow.FormatsFor(null!, true));
    }

    [Fact]
    public void 前回MP3でも変換できなければ最初の形式にする() => Ui.Run(() =>
    {
        // MP3 なしの環境：MP3 だった設定は最初の形式（WAV）にする
        ExportDialogViewModel mac = Dialog(nameof(AudioFormat.Mp3), false);
        Assert.True(mac.IsMp3);
        var window = new ExportWindow(mac, false);
        Assert.False(mac.IsMp3);
        Assert.Same(mac.Formats[0], mac.Format);
        Assert.Equal(mac.Formats.Count - 1, ((IEnumerable<object>)window.FindControl<ComboBox>("FormatBox")!.ItemsSource!).Count());
        Assert.True(mac.CanExport);
        // 理由と代わりの形式の注記を出す（Issue #124）
        TextBlock note = window.FindControl<TextBlock>("Mp3Note")!;
        Assert.True(note.IsVisible);
        Assert.Equal(PlatformLimitNotice.Mp3Export, note.Text);

        // MP3 ありの環境：MP3 のまま、ビットレートの行を出す
        ExportDialogViewModel win = Dialog(nameof(AudioFormat.Mp3), true);
        var window2 = new ExportWindow(win, true);
        window2.Show();
        Assert.True(win.IsMp3);
        Assert.True(window2.FindControl<WrapPanel>("BitrateRow")!.IsVisible);
        Assert.False(window2.FindControl<TextBlock>("Mp3Note")!.IsVisible);
        window2.Close();

        // MP3 以外の設定はそのまま
        ExportDialogViewModel wav = Dialog(nameof(AudioFormat.Wav24), false);
        _ = new ExportWindow(wav, false);
        Assert.Equal(AudioFormat.Wav24, wav.Format.Value);

        Assert.Throws<ArgumentNullException>(() => new ExportWindow(null!, true));
        Assert.NotNull(new ExportWindow());
    });

    [Fact]
    public void 書き出すでtrueキャンセルでfalseを返す() => Ui.Run(() =>
    {
        var owner = new Window();
        owner.Show();
        var ok = new ExportWindow(Dialog(null, false), false);
        Task<bool> okResult = ok.ShowDialog<bool>(owner);
        TestWindow.Flush();
        ok.FindControl<Button>("OkButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        Assert.True(okResult.Result);

        var cancel = new ExportWindow(Dialog(null, false), false);
        Task<bool> cancelResult = cancel.ShowDialog<bool>(owner);
        TestWindow.Flush();
        cancel.FindControl<Button>("CancelButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        Assert.False(cancelResult.Result);

        // 範囲の切り替えがつながっている
        ExportDialogViewModel vm = Dialog(null, false);
        var window = new ExportWindow(vm, false);
        window.FindControl<RadioButton>("StemsRadio")!.IsChecked = true;
        Assert.True(vm.Stems);
        owner.Close();
    });

    [Fact]
    public void 時間の範囲と周波数と曲の情報がつながっている() => Ui.Run(() =>
    {
        // Issue #179
        var vm = new ExportDialogViewModel(new SequencerSettings(), false, 2, new ExportSongInfo(true, "1.1～3.1", 8, "夏の歌"));
        var window = new ExportWindow(vm, false);
        window.Show();
        TestWindow.Flush();

        window.FindControl<ComboBox>("RangeBox")!.SelectedItem = vm.Ranges[2];
        Assert.True(vm.IsBarsRange);
        TextBox start = window.FindControl<TextBox>("StartBarBox")!;
        TextBox end = window.FindControl<TextBox>("EndBarBox")!;
        Assert.True(start.IsEffectivelyEnabled);
        Assert.Equal("1", start.Text);
        Assert.Equal("8", end.Text);
        start.Text = "3";
        end.Text = "2";
        TestWindow.Flush();
        Assert.Equal((3, 2), (vm.StartBar, vm.EndBar));
        Assert.False(vm.CanExport);
        Assert.False(window.FindControl<Button>("OkButton")!.IsEffectivelyEnabled);
        end.Text = "4";
        TestWindow.Flush();
        Assert.True(vm.CanExport);
        Assert.Equal("3 小節目の頭から 4 小節目の終わりまで", window.FindControl<TextBlock>("RangeText")!.Text);

        // 曲全体に戻すと小節の欄は触れない
        window.FindControl<ComboBox>("RangeBox")!.SelectedItem = vm.Ranges[0];
        TestWindow.Flush();
        Assert.False(start.IsEffectivelyEnabled);

        window.FindControl<ComboBox>("SampleRateBox")!.SelectedItem = vm.SampleRates[0];
        window.FindControl<ComboBox>("TailBox")!.SelectedItem = vm.Tails[3];
        Assert.Equal((44100, 4d), (vm.SampleRate.Value, vm.Tail.Value));

        TextBox title = window.FindControl<TextBox>("TitleBox")!;
        Assert.Equal("夏の歌", title.Text);
        title.Text = "冬の歌";
        window.FindControl<TextBox>("ArtistBox")!.Text = "マサ";
        TestWindow.Flush();
        Assert.Equal(new AudioTags("冬の歌", "マサ"), vm.ToOptions().Tags);
        window.Close();
    });
}
