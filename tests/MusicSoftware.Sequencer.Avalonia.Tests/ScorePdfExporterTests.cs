using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.ViewModels;
using Size = Avalonia.Size;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>楽譜の PDF の書き出しのテスト。</summary>
public class ScorePdfExporterTests
{
    /// <summary>音を measures 小節ぶん置いた ViewModel（楽譜＋TAB）。</summary>
    private static SequencerViewModel CreateVm(int measures)
    {
        SequencerViewModel vm = TestVm.Create();
        SequencerTrack track = vm.Document.SelectedTrack!;
        for (int i = 0; i < measures * 8; i++)
        {
            track.Notes.Add(new NoteEvent { Note = 55 + (i % 20), StartTick = i * 240, LengthTicks = 240, Velocity = 100 });
        }

        vm.Display = SequencerDisplay.ScoreAndTab;
        vm.Score.Rebuild();
        return vm;
    }

    [Fact]
    public void 題名と幅()
    {
        Assert.Equal("曲 － ギター", ScorePdfExporter.TitleOf("曲 *", "ギター"));
        Assert.Equal("無題 － ", ScorePdfExporter.TitleOf("無題", null));
        Assert.Equal(ScorePdfExporter.A4.Width - 96, ScorePdfExporter.ContentWidth(ScorePdfExporter.A4));
        Assert.Equal(200, ScorePdfExporter.ContentWidth(new Size(100, 100)));
        Assert.Equal(793.7, ScorePdfExporter.A4.Width, 1);
        Assert.Equal(1122.5, ScorePdfExporter.A4.Height, 1);
    }

    [Fact]
    public void 譜面がなければページを作らない()
    {
        // 配置なし・段のない配置
        Assert.Null(ScorePdfExporter.CreatePages((ScoreLayout?)null, "t", ScorePdfExporter.A4));
        ScoreLayout empty = ScoreLayout.Compute(new ScoreDocument(), new ScoreLayoutOptions(600, ScoreView.Score));
        Assert.Null(ScorePdfExporter.CreatePages(empty, "t", ScorePdfExporter.A4));

        // ドラムトラックは譜面を出さない
        SequencerViewModel vm = CreateVm(1);
        vm.ApplyTrackSettings(vm.Tracks[0], "ドラム", null, true);
        Assert.NotNull(vm.Score.Message);
        Assert.Null(ScorePdfExporter.CreatePages(vm.Score, "t", ScorePdfExporter.A4));
        using var stream = new MemoryStream();
        Assert.Equal(0, ScorePdfExporter.Export(vm.Score, "t", stream, ScorePdfExporter.A4));
        Assert.Equal(0, stream.Length);
        Assert.Throws<ArgumentNullException>(() => ScorePdfExporter.CreatePages((ScoreViewModel)null!, "t", ScorePdfExporter.A4));
        Assert.Throws<ArgumentNullException>(() => ScorePdfExporter.Export(vm.Score, "t", null!, ScorePdfExporter.A4));
    }

    [Fact]
    public void 長い曲はページに分け題名は1ページ目だけ() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(60);
        IReadOnlyList<ScorePage> pages = ScorePdfExporter.CreatePages(vm.Score, "曲 － トラック 1", ScorePdfExporter.A4)!;
        Assert.True(pages.Count >= 2);
        Assert.Equal("曲 － トラック 1", pages[0].Title);
        Assert.All(pages.Skip(1), p => Assert.Null(p.Title));
        Assert.Equal($"1 / {pages.Count}", pages[0].Footer);
        Assert.Equal(pages.Sum(p => p.Count), pages[0].Layout.Systems.Count);
        Assert.Equal(pages[0].Count, pages[1].First);
        Assert.Equal(ScorePdfExporter.A4.Width, pages[0].Width);
    });

    [Fact]
    public void PDFに書き出す() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(30);
        using var stream = new MemoryStream();
        int pages = ScorePdfExporter.Export(vm.Score, "曲 － トラック 1", stream, ScorePdfExporter.A4);
        Assert.True(pages >= 2);
        byte[] bytes = stream.ToArray();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));

        // ページ数が PDF のページの数と合う（/Type /Page の数）
        string text = System.Text.Encoding.Latin1.GetString(bytes);
        int count = System.Text.RegularExpressions.Regex.Matches(text, @"/Type\s*/Page\b").Count;
        Assert.Equal(pages, count);
    });
}
