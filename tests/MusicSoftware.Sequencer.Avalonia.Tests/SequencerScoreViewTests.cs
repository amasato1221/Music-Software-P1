using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Tests.Fakes;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>シーケンサー画面の楽譜の欄・PDF の書き出し・書き出しダイアログのテスト。</summary>
public class SequencerScoreViewTests
{
    private static SequencerViewModel CreateVm(int notes = 8)
    {
        SequencerViewModel vm = TestVm.Create();
        SequencerTrack track = vm.Document.SelectedTrack!;
        for (int i = 0; i < notes; i++)
        {
            track.Notes.Add(new NoteEvent { Note = 60 + (i % 12), StartTick = i * 480, LengthTicks = 480, Velocity = 100 });
        }

        vm.Display = SequencerDisplay.ScoreAndTab;
        vm.Score.Rebuild();
        return vm;
    }

    private sealed class RecordingShell : IDesktopShell
    {
        public List<string> Revealed { get; } = new();

        public void Reveal(string path) => Revealed.Add(path);

        public void MoveToTrash(string path)
        {
        }
    }

    [Fact]
    public void 再生位置の段へのスクロールとファイル名()
    {
        // 段がない・見えている → null
        Assert.Null(SequencerView.ScoreScrollTarget(null, 0, 500));
        Assert.Null(SequencerView.ScoreScrollTarget((100, 200), 50, 500));

        // 上にはみ出す・下にはみ出す → 段の上端
        Assert.Equal(100, SequencerView.ScoreScrollTarget((100, 200), 150, 500));
        Assert.Equal(400, SequencerView.ScoreScrollTarget((400, 200), 0, 500));

        Assert.Equal("曲.pdf", SequencerView.PdfFileName("曲 *"));
        Assert.Equal("無題.pdf", SequencerView.PdfFileName("無題"));
        Assert.Equal("曲 － ", SequencerView.PdfHeading("曲 *", null));
    }

    [Fact]
    public void 楽譜の欄を出し再生中は段を追う() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(200);
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        w.Render();
        Assert.True(view.FindControl<DockPanel>("ScoreArea")!.IsVisible);
        ScoreControl canvas = view.FindControl<ScoreControl>("ScoreCanvas")!;
        ScrollViewer scroll = view.FindControl<ScrollViewer>("ScoreScroll")!;
        Assert.Same(vm, canvas.DataContext);

        // 再生中：再生位置を描き、見えない段なら縦にスクロールする
        vm.TogglePlay();
        vm.Seek(180 * 480);
        view.OnTick();
        Assert.Equal(vm.PositionTick, canvas.Playhead);
        Assert.True(scroll.Offset.Y > 0);

        // 見えている段ならスクロールしない
        double offset = scroll.Offset.Y;
        view.OnTick();
        Assert.Equal(offset, scroll.Offset.Y);

        // 再生が止まった直後のタイマーで再生位置を消す
        vm.Player.Stop();
        view.OnTick();
        Assert.Null(canvas.Playhead);

        // ピアノロールのときは楽譜を追わない
        vm.Display = SequencerDisplay.PianoRoll;
        vm.TogglePlay();
        view.OnTick();
        Assert.Null(canvas.Playhead);
        vm.StopTransport();
    });

    [Fact]
    public void PDFの書き出しダイアログがないと何もしない() => Ui.Run(() =>
    {
        var view = new SequencerView(CreateVm());
        Assert.Null(view.Dialogs);
        Assert.False(view.ExportScorePdf());
    });

    [Fact]
    public void PDFの書き出しの流れ() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        SequencerViewModel vm = CreateVm();
        var dialogs = new FakeDialogs();
        var shell = new RecordingShell();
        var view = new SequencerView(vm) { Dialogs = dialogs, Shell = shell };
        using var w = new TestWindow(view, 1400, 900);

        // 保存先を選ばなかった
        Assert.False(view.ExportScorePdf());
        Assert.Equal(ScorePdfExporter.Filter, dialogs.SaveFilters[0]);
        Assert.Equal("無題.pdf", dialogs.SaveDefaultNames[0]);

        // 書けない場所（フォルダがない）
        dialogs.SaveResults.Enqueue(Path.Combine(files.Folder, "ない", "a.pdf"));
        Assert.False(view.ExportScorePdf());
        Assert.StartsWith("PDF に書き出せませんでした。", dialogs.Errors[^1]);

        // 書き出して場所を開かない・開く（ボタンから）
        string path = files.PathOf("score.pdf");
        dialogs.SaveResults.Enqueue(path);
        dialogs.ConfirmResults.Enqueue(false);
        Assert.True(view.ExportScorePdf());
        Assert.True(new FileInfo(path).Length > 0);
        Assert.Contains("1 ページ", dialogs.Confirms[^1]);
        Assert.Empty(shell.Revealed);

        dialogs.SaveResults.Enqueue(path);
        dialogs.ConfirmResults.Enqueue(true);
        view.FindControl<Button>("PdfButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(path, Assert.Single(shell.Revealed));

        // 書き出す譜面がない（ドラムトラック）：保存先を聞かずに知らせる
        int saves = dialogs.SaveDefaultNames.Count;
        vm.ApplyTrackSettings(vm.Tracks[0], "ドラム", null, true);
        Assert.False(view.ExportScorePdf());
        Assert.Equal(saves, dialogs.SaveDefaultNames.Count);
        Assert.StartsWith("書き出す譜面がありません", dialogs.Errors[^1]);
    });

    [Fact]
    public void 書き出しダイアログはOSのMP3の有無を渡して開く() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        ExportWindow? shown = null;
        view.ShowExport = d =>
        {
            shown = d;
            return Task.FromResult(false);
        };

        // キャンセルなので書き出さない（MP3 を使えない環境なので形式に MP3 は出ない）
        Assert.False(vm.ExportAudioAsync().Result);
        Assert.NotNull(shown);
        var formats = (IEnumerable<Choice<MusicSoftware.Sequencer.Export.AudioFormat>>)shown!.FindControl<ComboBox>("FormatBox")!.ItemsSource!;
        Assert.DoesNotContain(formats, f => f.Value == MusicSoftware.Sequencer.Export.AudioFormat.Mp3);
    });

    [Fact]
    public void 既定の書き出しダイアログの出し方() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var loose = new SequencerView(vm);
        Assert.False(loose.ShowExport(new ExportWindow()).Result);

        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        var dialog = new ExportWindow();
        Task<bool> result = view.ShowExport(dialog);
        TestWindow.Flush();
        dialog.Close(true);
        TestWindow.Flush();
        Assert.True(result.Result);
    });

    [Fact]
    public void モードの作成でダイアログとOSの部品を画面に渡す() => Ui.Run(() =>
    {
        ModeContext context = new TestEnvironment().CreateContext();
        var factory = new SequencerModeViewFactory(context);
        var view = Assert.IsType<SequencerView>(factory.CreateView());
        Assert.Same(context.Dialogs, view.Dialogs);
        Assert.Same(context.DesktopShell, view.Shell);
    });
}
