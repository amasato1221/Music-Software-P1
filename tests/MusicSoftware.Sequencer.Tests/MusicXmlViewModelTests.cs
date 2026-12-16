using System.Text;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// シーケンサーの画面の MusicXML の読み込み・書き出しと、楽譜の PDF 書き出しのテスト（U-MX-60〜）。
/// 条件の組み合わせは docs/tests/シーケンサー_テスト仕様書.md 3.27 の MCC 表。
/// </summary>
public sealed class MusicXmlViewModelTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private readonly SequencerModule _module;

    public MusicXmlViewModelTests() => _module = new SequencerModule(_env.CreateContext());

    private SequencerViewModel Vm => _module.Sequencer;

    private SequencerProject Project => Vm.Document.Project;

    public void Dispose()
    {
        _module.Dispose();
        _dir.Dispose();
    }

    private string WriteScore(string name, double tempo = 90, string key = "<key><fifths>-1</fifths></key>", string time = "<time><beats>3</beats><beat-type>4</beat-type></time>", bool harmony = true)
    {
        string h = harmony ? "<harmony><root><root-step>F</root-step></root><kind>major</kind></harmony>" : string.Empty;
        string xml = "<score-partwise><part-list><score-part id=\"P1\"><part-name>ピアノ</part-name></score-part></part-list><part id=\"P1\"><measure>"
            + $"<attributes><divisions>1</divisions>{key}{time}</attributes><sound tempo=\"{tempo}\"/>{h}"
            + "<note><pitch><step>F</step><octave>4</octave></pitch><duration>3</duration></note></measure></part></score-partwise>";
        string path = _dir.File(name);
        File.WriteAllText(path, xml, Encoding.UTF8);
        return path;
    }

    private void AddNote() =>
        Vm.Document.History.Execute(new AddNotesCommand(Vm.Document.SelectedTrack!, new[] { new NoteEvent(0, 480, 60, 100) }));

    [Fact]
    public void U_MX_60_空の曲に読み込む_設定とコードも合わせる_1回で元に戻せる()
    {
        int before = Project.Tracks.Count;
        _env.Dialogs.OpenResults.Enqueue(new[] { WriteScore("a.musicxml") });
        Assert.Same(Vm.ImportMusicXmlCommand, Vm.ImportMusicXmlCommand);   // 2回目は作り直さない
        Assert.Same(Vm.ExportMusicXmlCommand, Vm.ExportMusicXmlCommand);
        Vm.ImportMusicXmlCommand.Execute(null);

        Assert.Equal(before + 1, Project.Tracks.Count);
        Assert.Equal("ピアノ", Project.Tracks[^1].Name);
        Assert.Equal(Project.Tracks.Count - 1, Vm.Document.SelectedTrackIndex);
        Assert.Equal(90, Project.Tempo);
        Assert.Equal((3, 4), (Project.Numerator, Project.Denominator));
        Assert.Equal((5, Scales.Major.Name), (Project.KeyRoot, Project.ScaleName));
        Assert.Equal("F", Assert.Single(Project.ChordTrack).Name);
        string message = _env.Status.Messages[^1];
        Assert.Contains("MusicXML を読み込みました：a.musicxml（トラック「ピアノ」、音符 1 個）。", message);
        Assert.Contains("テンポ・拍子・調をファイルに合わせました。", message);
        Assert.Contains("コード名 1 個をコードトラックに入れました。", message);

        Vm.Undo();
        Assert.Equal(before, Project.Tracks.Count);
        Assert.Empty(Project.ChordTrack);
        Assert.Equal(120, Project.Tempo);
        Assert.Equal((4, 4), (Project.Numerator, Project.Denominator));
        Assert.Equal(0, Project.KeyRoot);
    }

    [Fact]
    public void U_MX_61_音のある曲_コードトラックありなら設定もコードも変えない()
    {
        AddNote();
        Project.ChordTrack.Add(new ChordRegion(0, 1920, "C"));
        _env.Dialogs.OpenResults.Enqueue(new[] { WriteScore("b.xml") });
        Assert.True(Vm.ImportMusicXml());
        Assert.Equal(120, Project.Tempo);
        Assert.Equal(4, Project.Numerator);
        Assert.Equal("C", Assert.Single(Project.ChordTrack).Name);
        string message = _env.Status.Messages[^1];
        Assert.DoesNotContain("テンポ・拍子・調", message);
        Assert.Contains("コードトラックに入力があるため、コード名は読み込んでいません。", message);
    }

    [Fact]
    public void U_MX_62_空の曲でもファイルに書いていない設定は変えない()
    {
        var result = new MusicXmlImportResult(new SequencerTrack { Name = "x" }, null, null, null, Array.Empty<ChordRegion>(), 1, new[] { "知らせ。" });
        string message = Vm.ApplyMusicXml(result, "c.musicxml");
        Assert.Equal(120, Project.Tempo);
        Assert.DoesNotContain("テンポ・拍子・調", message);
        Assert.DoesNotContain("コード", message);
        Assert.EndsWith("知らせ。", message);
        Assert.Throws<ArgumentNullException>(() => Vm.ApplyMusicXml(null!, "x"));
        Assert.Throws<ArgumentNullException>(() => SequencerViewModel.DescribeMusicXmlImport(null!, "x", false, false));
    }

    [Theory]
    [InlineData(true, false, true)]    // テンポだけ
    [InlineData(false, true, true)]    // 拍子だけ
    [InlineData(false, false, true)]   // 調だけ（下で key を入れる）
    public void U_MX_63_空の曲で一部の設定だけ書いてある(bool tempo, bool time, bool key)
    {
        var result = new MusicXmlImportResult(
            new SequencerTrack(),
            tempo ? 77 : null,
            time ? (6, 8) : null,
            key && !tempo && !time ? (2, Scales.NaturalMinor) : null,
            Array.Empty<ChordRegion>(),
            1,
            Array.Empty<string>());
        string message = Vm.ApplyMusicXml(result, "d.musicxml");
        Assert.Equal(tempo ? 77 : 120, Project.Tempo);
        Assert.Equal(time ? (6, 8) : (4, 4), (Project.Numerator, Project.Denominator));
        Assert.Equal(key && !tempo && !time ? 2 : 0, Project.KeyRoot);
        Assert.Contains("テンポ・拍子・調をファイルに合わせました。", message);
    }

    [Fact]
    public void U_MX_64_トラックが上限なら読み込まない_選ばなければ何もしない_読めなければエラー()
    {
        _env.Dialogs.OpenResults.Enqueue(Array.Empty<string>());
        Assert.False(Vm.ImportMusicXml());

        string bad = _dir.File("bad.musicxml");
        File.WriteAllText(bad, "<score-timewise/>");
        _env.Dialogs.OpenResults.Enqueue(new[] { bad });
        int before = Project.Tracks.Count;
        Assert.False(Vm.ImportMusicXml());
        Assert.Equal(before, Project.Tracks.Count);
        Assert.Contains("MusicXML を読み込めませんでした。", _env.Dialogs.Errors[^1]);

        while (Project.Tracks.Count < SequencerProject.MaxTracks)
        {
            Project.Tracks.Add(new SequencerTrack());
        }

        _env.Dialogs.OpenResults.Enqueue(new[] { WriteScore("e.musicxml") });
        Assert.False(Vm.ImportMusicXml());
        Assert.Contains("MusicXML を読み込めません", _env.Status.Messages[^1]);
    }

    [Fact]
    public void U_MX_65_書き出し_保存先と既定の名前_パートの数を知らせる()
    {
        AddNote();
        string path = _dir.File("out.musicxml");
        _env.Dialogs.SaveResults.Enqueue(path);
        Vm.ExportMusicXmlCommand.Execute(null);
        Assert.Equal(MusicXmlExporter.Filter, _env.Dialogs.SaveFilters[^1]);
        Assert.Equal("無題.musicxml", _env.Dialogs.SaveDefaultNames[^1]);
        Assert.True(File.Exists(path));
        Assert.Equal("MusicXML に書き出しました：out.musicxml（1 パート）。", _env.Status.Messages[^1]);
        MusicXmlImportResult back = MusicXmlImporter.Import(File.OpenRead(path));
        Assert.Single(back.Track.Notes);
    }

    [Fact]
    public void U_MX_66_書き出し_書き出せるトラックがない_保存先を選ばない_書けない()
    {
        Vm.Document.SelectedTrack!.IsDrum = true;
        foreach (SequencerTrack t in Project.Tracks)
        {
            t.IsDrum = true;
        }

        Assert.False(Vm.ExportMusicXml());
        Assert.Contains("書き出せるトラックがありません", _env.Dialogs.Errors[^1]);
        Assert.Empty(_env.Dialogs.SaveFilters);

        Project.Tracks[0].IsDrum = false;
        Assert.False(Vm.ExportMusicXml());                               // 保存先を選ばない
        _env.Dialogs.SaveResults.Enqueue(_dir.File(Path.Combine("ない", "x.musicxml")));
        Assert.False(Vm.ExportMusicXml());                               // フォルダがなく書けない
        Assert.Contains("MusicXML に書き出せませんでした。", _env.Dialogs.Errors[^1]);
    }

    [Theory]
    [InlineData(SequencerDisplay.PianoRoll, false, false)]
    [InlineData(SequencerDisplay.Score, false, false)]
    [InlineData(SequencerDisplay.Tab, false, true)]
    [InlineData(SequencerDisplay.ScoreAndTab, false, true)]
    [InlineData(SequencerDisplay.Tab, true, false)]      // ドラムを選んでいる
    public void U_MX_67_TAB譜を付けるのは表示中の選択トラックだけ(SequencerDisplay display, bool drum, bool expected)
    {
        Vm.Display = display;
        Vm.Document.SelectedTrack!.IsDrum = drum;
        MusicXmlExportOptions options = Vm.CurrentMusicXmlOptions();
        Assert.Equal(expected, ReferenceEquals(options.TabTrack, Vm.Document.SelectedTrack));
        Assert.Equal(expected, options.TabTrack is not null);
        Assert.Equal(Vm.Score.SelectedGrid.Ticks, options.GridTicks);
        Assert.Equal("無題", options.Title);
    }

    [Fact]
    public void U_MX_68_書き出しの知らせにTABのトラック名()
    {
        AddNote();
        Vm.Display = SequencerDisplay.Tab;
        _env.Dialogs.SaveResults.Enqueue(_dir.File("tab.musicxml"));
        Assert.True(Vm.ExportMusicXml());
        Assert.Contains($"「{Vm.Document.SelectedTrack!.Name}」に TAB 譜を付けています。", _env.Status.Messages[^1]);
    }

    [Fact]
    public void U_MX_69_楽譜のPDF_書き出し_ページ数を知らせる()
    {
        string path = _dir.File("score.pdf");
        _env.Dialogs.SaveResults.Enqueue(path);
        Assert.True(Vm.ExportScorePdf(stream =>
        {
            stream.WriteByte(1);
            return 2;
        }));
        Assert.Equal(ImagePdfWriter.Filter, _env.Dialogs.SaveFilters[^1]);
        Assert.Equal("無題.pdf", _env.Dialogs.SaveDefaultNames[^1]);
        Assert.Equal(1, new FileInfo(path).Length);
        Assert.Equal("楽譜を PDF に書き出しました：score.pdf（2 ページ）。", _env.Status.Messages[^1]);
        Assert.Throws<ArgumentNullException>(() => Vm.ExportScorePdf(null!));
    }

    [Fact]
    public void U_MX_70_楽譜のPDF_譜面がない_保存先を選ばない_書けない()
    {
        bool called = false;
        int Write(Stream s)
        {
            called = true;
            throw new IOException("書けない");
        }

        Vm.Document.SelectedTrack!.IsDrum = true;
        Vm.Score.Rebuild();
        Assert.False(Vm.ExportScorePdf(Write));
        Assert.Contains("ドラムトラック", _env.Dialogs.Errors[^1]);
        Assert.False(called);

        Vm.Document.SelectedTrack!.IsDrum = false;
        Vm.Score.Rebuild();
        Assert.False(Vm.ExportScorePdf(Write));                  // 保存先を選ばない
        Assert.False(called);
        _env.Dialogs.SaveResults.Enqueue(_dir.File("x.pdf"));
        Assert.False(Vm.ExportScorePdf(Write));
        Assert.True(called);
        Assert.Contains("PDF に書き出せませんでした。", _env.Dialogs.Errors[^1]);
    }

    [Fact]
    public void U_MX_71_トラックがなければ譜面がない知らせ()
    {
        while (Project.Tracks.Count > 0)
        {
            Vm.Document.History.Execute(new RemoveTrackCommand(Project, Project.Tracks[^1]));
        }

        Vm.Document.SelectedTrackIndex = -1;
        Vm.Score.Rebuild();
        Assert.False(Vm.ExportScorePdf(_ => 1));
        Assert.Equal("トラックがありません。", _env.Dialogs.Errors[^1]);
    }

    [Fact]
    public void U_MX_72_音声トラックを選んでいればTABは付けない()
    {
        Vm.Display = SequencerDisplay.Tab;
        Vm.Document.SelectedTrack!.Kind = TrackKind.Audio;
        Assert.Null(Vm.CurrentMusicXmlOptions().TabTrack);
    }
}
