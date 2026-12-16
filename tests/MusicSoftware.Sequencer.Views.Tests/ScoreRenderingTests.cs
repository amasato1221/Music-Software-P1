using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.Views.Controls;

namespace MusicSoftware.Sequencer.Views.Tests;

/// <summary>
/// 楽譜・TAB譜を実際に描いて、例外が出ないこと・インクが描かれること・印刷の文書ができることを確かめる。
/// 描いた画像は TestResults/score-images に保存する（目で確かめるため）。WPF は STA スレッドで動かす。
/// </summary>
public class ScoreRenderingTests
{
    private static readonly string OutputDir = FindOutputDir();
    private static readonly object Gate = new();

    public static TheoryData<string, ScoreView, ClefMode, double> Cases => new()
    {
        { "score_treble", ScoreView.Score, ClefMode.Auto, 900 },
        { "score_and_tab_guitar", ScoreView.ScoreAndTab, ClefMode.Treble8vb, 900 },
        { "tab_only", ScoreView.Tab, ClefMode.Auto, 900 },
        { "grand_staff_narrow", ScoreView.Score, ClefMode.Grand, 420 },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void 描画できる_インクがある_画像を保存(string name, ScoreView view, ClefMode clef, double width)
    {
        RunSta(() =>
        {
            var (score, roll, track) = CreateSample(clef);
            score.View = view;
            score.SetWidth(width);
            roll.SelectNote(track.Notes[0], false);
            ScoreLayout layout = score.Layout!;

            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, layout.TotalHeight));
                ScoreRenderer.Draw(dc, layout, 0, layout.Systems.Count, 0, score.Selection, 960, 1.0);
            }

            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(layout.TotalHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            Save(bitmap, name + ".png");
            // TAB だけの譜面は線が細く黒い部分が少ないため、基準は 0.2% とする
            double ratio = DarkPixelRatio(bitmap);
            Assert.True(ratio > 0.002, $"譜面が描かれていない（黒い点の割合 {ratio:P2}）");
        });
    }

    [Fact]
    public void フォントが読み込める()
    {
        RunSta(() =>
        {
            Typeface face = ScoreRenderer.MusicFace;
            Assert.True(face.TryGetGlyphTypeface(out GlyphTypeface glyphs), "Bravura を読み込めない");
            Assert.True(glyphs.CharacterToGlyphMap.ContainsKey(0xE050), "ト音記号の文字がない");
        });
    }

    [Fact]
    public void 画面の部品で描ける()
    {
        RunSta(() =>
        {
            var (score, _, _) = CreateSample(ClefMode.Auto);
            var control = new ScoreControl();
            control.DataContext = score;
            control.Measure(new Size(700, double.PositiveInfinity));
            control.Arrange(new Rect(control.DesiredSize));
            Assert.True(control.DesiredSize.Height > 100);
        });
    }

    [Fact]
    public void 印刷の文書ができる_ページに分かれる()
    {
        RunSta(() =>
        {
            var (score, _, track) = CreateSample(ClefMode.Auto);

            // 長い曲にする（約160小節、楽譜＋TAB で A4 1ページに収まらない量）
            score.View = ScoreView.ScoreAndTab;
            for (int i = 0; i < 640; i++)
            {
                track.Notes.Add(new NoteEvent(1920 * 4 + (i * 480), 480, 60 + (i % 12), 100));
            }

            score.Rebuild();
            var a4 = new Size(793.7, 1122.5);
            var document = ScorePrinter.CreateDocument(score, "テスト － トラック 1", a4);
            Assert.NotNull(document);
            Assert.True(document.Pages.Count >= 2, $"ページが分かれていない（{document.Pages.Count} ページ）");

            // 1ページ目を画像にして保存
            var page = document.Pages[0].GetPageRoot(false)!;
            var bitmap = new RenderTargetBitmap((int)a4.Width, (int)a4.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(page);
            Save(bitmap, "print_page1.png");
            double ratio = DarkPixelRatio(bitmap);
            Assert.True(ratio > 0.002, $"印刷の1ページ目が空（黒い点の割合 {ratio:P2}）");

            // 表示できない（ドラム）なら null
            track.IsDrum = true;
            score.Rebuild();
            Assert.Null(ScorePrinter.CreateDocument(score, "x", a4));
        });
    }

    [Fact]
    public void PDFに書き出せる_A4で印刷と同じページ数_譜面がなければ例外()
    {
        RunSta(() =>
        {
            var (score, _, track) = CreateSample(ClefMode.Auto);
            score.View = ScoreView.ScoreAndTab;
            for (int i = 0; i < 640; i++)
            {
                track.Notes.Add(new NoteEvent(1920 * 4 + (i * 480), 480, 60 + (i % 12), 100));
            }

            score.Rebuild();
            var ms = new MemoryStream();
            int pages = ScorePdfExporter.Write(score, "テスト － トラック 1", ms);
            int printed = ScorePrinter.CreateDocument(score, "テスト － トラック 1", ScorePdfExporter.A4)!.Pages.Count;
            Assert.Equal(printed, pages);
            Assert.True(pages >= 2);
            string text = System.Text.Encoding.Latin1.GetString(ms.ToArray());
            Assert.StartsWith("%PDF-1.4", text);
            Assert.Contains($"/Count {pages}", text);
            Assert.Contains("/Width 2481 /Height 3508", text);
            Assert.True(ms.CanWrite);
            Directory.CreateDirectory(OutputDir);
            File.WriteAllBytes(Path.Combine(OutputDir, "score.pdf"), ms.ToArray());

            track.IsDrum = true;
            score.Rebuild();
            Assert.Throws<InvalidDataException>(() => ScorePdfExporter.Write(score, "x", new MemoryStream()));
            Assert.Throws<ArgumentNullException>(() => ScorePdfExporter.Write(null!, "x", new MemoryStream()));
            Assert.Throws<ArgumentNullException>(() => ScorePdfExporter.Write(score, "x", null!));
        });
    }

    private static (ScoreViewModel Score, PianoRollViewModel Roll, SequencerTrack Track) CreateSample(ClefMode clef)
    {
        var doc = new SequencerDocument();
        doc.Project.KeyRoot = 2; // D メジャー（♯2つ）
        SequencerTrack track = doc.Project.Tracks[0];
        track.Notation.Clef = clef;

        // 1小節目：4分音符・付点・休符・和音・臨時記号
        track.Notes.Add(new NoteEvent(0, 480, 62, 100));
        track.Notes.Add(new NoteEvent(480, 720, 66, 100));
        track.Notes.Add(new NoteEvent(1440, 240, 65, 100));
        track.Notes.Add(new NoteEvent(1680, 240, 50, 100));

        // 2小節目：和音（D/F#）と小節をまたぐタイ
        foreach (int n in new[] { 54, 57, 62, 66 })
        {
            track.Notes.Add(new NoteEvent(1920, 960, n, 100));
        }

        track.Notes.Add(new NoteEvent(2880 + 480, 1440, 81, 100));

        // 3小節目：16分音符と加線の音
        for (int i = 0; i < 8; i++)
        {
            track.Notes.Add(new NoteEvent(3840 + 960 + (i * 120), 120, 40 + (i * 7), 100));
        }

        track.Notation.ChordDiagrams.Add(new ChordDiagramMark(0, "D", ChordShapeFinder.Find(Audio.Music.ChordSymbol.Parse("D"), track.Notation.TuningNotes)!.Frets));
        track.Notation.ChordDiagrams.Add(new ChordDiagramMark(1920, "D/F#", ChordShapeFinder.Find(Audio.Music.ChordSymbol.Parse("D/F#"), track.Notation.TuningNotes)!.Frets));
        track.Notation.ChordDiagrams.Add(new ChordDiagramMark(3840, "Bm", ChordShapeFinder.Find(Audio.Music.ChordSymbol.Parse("Bm"), track.Notation.TuningNotes)!.Frets));

        var roll = new PianoRollViewModel(doc);
        var score = new ScoreViewModel(doc, roll);
        return (score, roll, track);
    }

    private static double DarkPixelRatio(BitmapSource bitmap)
    {
        int stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        long dark = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] > 0 && pixels[i] + pixels[i + 1] + pixels[i + 2] < 300)
            {
                dark++;
            }
        }

        return (double)dark / (pixels.Length / 4);
    }

    private static void Save(BitmapSource bitmap, string fileName)
    {
        Directory.CreateDirectory(OutputDir);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream stream = File.Create(Path.Combine(OutputDir, fileName));
        encoder.Save(stream);
    }

    private static string FindOutputDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MusicSoftware.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? Path.GetTempPath(), "TestResults", "score-images");
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                // pack://application: を使えるようにする（アプリの外で WPF のリソースを読むため）
                lock (Gate)
                {
                    _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                }

                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("描画のテストで例外が出ました。", error);
        }
    }
}
