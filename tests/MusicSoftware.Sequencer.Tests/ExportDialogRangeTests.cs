using System.ComponentModel;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>書き出しダイアログの時間の範囲・周波数・余韻・曲の情報（Issue #179）のテスト。</summary>
public sealed class ExportDialogRangeTests
{
    private static readonly ExportSongInfo Info = new(true, "3.1～5.1", 12, "夏の歌");

    private static ExportDialogViewModel Create(SequencerSettings? s = null, ExportSongInfo? song = null, bool mp3 = true, int stems = 2) =>
        new(s ?? new SequencerSettings(), mp3, stems, song ?? Info);

    private static List<string?> Changes(ExportDialogViewModel d)
    {
        var names = new List<string?>();
        ((INotifyPropertyChanged)d).PropertyChanged += (_, e) => names.Add(e.PropertyName);
        return names;
    }

    [Fact]
    public void 既定値()
    {
        ExportDialogViewModel d = Create();
        Assert.Equal(new[] { "曲全体", "ループ範囲", "小節で指定" }, d.Ranges.Select(r => r.Label));
        Assert.Equal(new[] { 44100, 48000 }, d.SampleRates.Select(r => r.Value));
        Assert.Equal(new[] { "なし", "1 秒", "2 秒", "4 秒", "8 秒" }, d.Tails.Select(t => t.Label));
        Assert.Equal(ExportRangeKind.Whole, d.Range.Value);
        Assert.False(d.IsBarsRange);
        Assert.Equal((1, 12), (d.StartBar, d.EndBar));
        Assert.Equal(48000, d.SampleRate.Value);
        Assert.Equal(2, d.Tail.Value);
        Assert.Equal("夏の歌", d.Title);
        Assert.Equal(string.Empty, d.Artist);
        Assert.Same(Info, d.Song);
        Assert.True(d.CanExport);
        Assert.Equal("曲の最初から最後の音まで（12 小節）", d.RangeDescription);
    }

    [Fact]
    public void 曲の様子がなければ空のものを使う()
    {
        var d = new ExportDialogViewModel(new SequencerSettings(), true, 1);
        Assert.Same(ExportSongInfo.Empty, d.Song);
        Assert.Equal((1, 1), (d.StartBar, d.EndBar));
        Assert.Equal(string.Empty, d.Title);
        d.Range = d.Ranges[1];
        Assert.False(d.CanExport);
    }

    [Fact]
    public void 設定から読む_おかしな値は既定値()
    {
        var s = new SequencerSettings { ExportSampleRate = 44100, ExportTailSeconds = 8, ExportArtist = "マサ" };
        ExportDialogViewModel d = Create(s);
        Assert.Equal((44100, 8d, "マサ"), (d.SampleRate.Value, d.Tail.Value, d.Artist));

        var bad = new SequencerSettings { ExportSampleRate = 22050, ExportTailSeconds = 3, ExportArtist = null! };
        ExportDialogViewModel b = Create(bad);
        Assert.Equal((48000, 2d, string.Empty), (b.SampleRate.Value, b.Tail.Value, b.Artist));
    }

    [Fact]
    public void 曲の小節数は範囲に収める()
    {
        Assert.Equal(1, Create(song: Info with { SongBars = 0 }).EndBar);
        Assert.Equal(ExportRange.MaxBar, Create(song: Info with { SongBars = 100000 }).EndBar);
    }

    [Fact]
    public void 範囲を変えると関係する表示も変わる()
    {
        ExportDialogViewModel d = Create();
        List<string?> names = Changes(d);
        d.Range = d.Ranges[2];
        Assert.True(d.IsBarsRange);
        Assert.Contains(nameof(d.IsBarsRange), names);
        Assert.Contains(nameof(d.RangeDescription), names);
        Assert.Contains(nameof(d.CanExport), names);
        Assert.Contains(nameof(d.Message), names);
        Assert.Equal("1 小節目の頭から 12 小節目の終わりまで", d.RangeDescription);

        // 同じもの・null は無視
        names.Clear();
        d.Range = d.Ranges[2];
        d.Range = null!;
        Assert.Empty(names);
        Assert.Equal(ExportRangeKind.Bars, d.Range.Value);
    }

    // ループ範囲：選んでいる かつ ループ範囲がない → 書き出せない（複数条件網羅）
    [Theory]
    [InlineData(ExportRangeKind.Loop, false, false)]
    [InlineData(ExportRangeKind.Loop, true, true)]
    [InlineData(ExportRangeKind.Whole, false, true)]
    [InlineData(ExportRangeKind.Bars, false, true)]
    public void ループ範囲がないとき(ExportRangeKind kind, bool hasLoop, bool canExport)
    {
        ExportDialogViewModel d = Create(song: Info with { HasLoop = hasLoop });
        d.Range = d.Ranges.First(r => r.Value == kind);
        Assert.Equal(canExport, d.CanExport);
        Assert.Equal(canExport, d.Message.Length == 0);
        if (!canExport)
        {
            Assert.StartsWith("ループ範囲が決まっていません。", d.Message);
            Assert.Equal("ループ範囲が決まっていません。", d.RangeDescription);
        }
    }

    [Fact]
    public void ループ範囲の説明()
    {
        ExportDialogViewModel d = Create();
        d.Range = d.Ranges[1];
        Assert.Equal("ループ範囲：3.1～5.1（小節.拍）", d.RangeDescription);
    }

    // 小節：選んでいる かつ 終わり＜始まり → 書き出せない（複数条件網羅）
    [Theory]
    [InlineData(ExportRangeKind.Bars, 5, 4, false)]
    [InlineData(ExportRangeKind.Bars, 4, 4, true)]
    [InlineData(ExportRangeKind.Bars, 4, 9, true)]
    [InlineData(ExportRangeKind.Whole, 5, 4, true)]
    public void 小節の指定(ExportRangeKind kind, int start, int end, bool canExport)
    {
        ExportDialogViewModel d = Create();
        d.Range = d.Ranges.First(r => r.Value == kind);
        d.StartBar = start;
        d.EndBar = end;
        Assert.Equal(canExport, d.CanExport);
        if (!canExport)
        {
            Assert.Equal("終わりの小節は、始まりの小節と同じかそれより後にしてください。", d.Message);
        }
    }

    [Fact]
    public void 小節は1から上限に収め_変わったら知らせる()
    {
        ExportDialogViewModel d = Create();
        List<string?> names = Changes(d);
        d.StartBar = 0;
        Assert.Equal(1, d.StartBar);
        Assert.Empty(names); // 1 のまま（変わらない）
        d.EndBar = 20000;
        Assert.Equal(ExportRange.MaxBar, d.EndBar);
        Assert.Contains(nameof(d.EndBar), names);
        Assert.Contains(nameof(d.RangeDescription), names);
        Assert.Contains(nameof(d.CanExport), names);
        d.StartBar = 3;
        Assert.Contains(nameof(d.StartBar), names);
    }

    [Fact]
    public void ほかの理由が先に出る()
    {
        // MP3 が使えない理由は範囲の理由より先
        ExportDialogViewModel d = Create(song: Info with { HasLoop = false }, mp3: false);
        d.Format = d.Formats.First(f => f.Value == AudioFormat.Mp3);
        d.Range = d.Ranges[1];
        Assert.StartsWith("この PC では MP3", d.Message);

        // ステムにできるトラックがない理由も範囲の理由より先
        ExportDialogViewModel s = Create(song: Info with { HasLoop = false }, stems: 0);
        s.Stems = true;
        s.Range = s.Ranges[1];
        Assert.StartsWith("ノートのあるトラックがない", s.Message);
    }

    [Fact]
    public void 周波数と余韻と曲の情報の変更()
    {
        ExportDialogViewModel d = Create();
        d.SampleRate = d.SampleRates[0];
        d.SampleRate = null!;
        d.Tail = d.Tails[0];
        d.Tail = null!;
        d.Title = null!;
        d.Artist = null!;
        Assert.Equal((44100, 0d, string.Empty, string.Empty), (d.SampleRate.Value, d.Tail.Value, d.Title, d.Artist));
    }

    [Theory]
    [InlineData(ExportRangeKind.Whole)]
    [InlineData(ExportRangeKind.Loop)]
    [InlineData(ExportRangeKind.Bars)]
    public void 書き出しの設定にする_範囲(ExportRangeKind kind)
    {
        ExportDialogViewModel d = Create();
        d.Range = d.Ranges.First(r => r.Value == kind);
        d.StartBar = 9;
        d.EndBar = 16;
        ExportRange range = d.ToOptions().Range;
        Assert.Equal(kind, range.Kind);
        ExportRange expected = kind switch
        {
            ExportRangeKind.Loop => ExportRange.Loop,
            ExportRangeKind.Bars => ExportRange.Bars(9, 16),
            _ => ExportRange.Whole,
        };
        Assert.Equal(expected, range);
    }

    // 曲の情報：曲名・作者名とも空なら null（判定条件・条件網羅）
    [Theory]
    [InlineData("", "", null, null, true)]
    [InlineData("  ", " ", null, null, true)]
    [InlineData(" 曲 ", "", "曲", "", false)]
    [InlineData("", " 作者 ", "", "作者", false)]
    [InlineData("曲", "作者", "曲", "作者", false)]
    public void 書き出しの設定にする_曲の情報(string title, string artist, string? expectedTitle, string? expectedArtist, bool isNull)
    {
        ExportDialogViewModel d = Create();
        d.Title = title;
        d.Artist = artist;
        AudioTags? tags = d.ToOptions().Tags;
        if (isNull)
        {
            Assert.Null(tags);
        }
        else
        {
            Assert.Equal(new AudioTags(expectedTitle, expectedArtist), tags);
        }
    }

    [Fact]
    public void 書き出しの設定にする_周波数と余韻()
    {
        ExportDialogViewModel d = Create();
        d.SampleRate = d.SampleRates[0];
        d.Tail = d.Tails[4];
        ExportOptions o = d.ToOptions();
        Assert.Equal((44100, 8d), (o.SampleRate, o.TailSeconds));
    }

    [Fact]
    public void 設定へ戻す_範囲と曲名は覚えない()
    {
        var s = new SequencerSettings();
        ExportDialogViewModel d = Create(s);
        d.SampleRate = d.SampleRates[0];
        d.Tail = d.Tails[1];
        d.Artist = " マサ ";
        d.Range = d.Ranges[2];
        d.SaveTo(s);
        Assert.Equal((44100, 1d, "マサ"), (s.ExportSampleRate, s.ExportTailSeconds, s.ExportArtist));

        // 次に開くと範囲は曲全体に戻る
        Assert.Equal(ExportRangeKind.Whole, Create(s).Range.Value);
    }

    [Fact]
    public void 曲の様子を曲から作る()
    {
        Assert.Throws<ArgumentNullException>(() => ExportSongInfo.From(null!, "a"));
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480 * 4 * 5, 60, 100));
        p.Loop = new LoopRange { Enabled = false, StartTick = 480 * 4 * 2, EndTick = (480 * 4 * 4) + 480 };
        ExportSongInfo info = ExportSongInfo.From(p, "曲");
        Assert.Equal(new ExportSongInfo(true, "3.1～5.2", 5, "曲"), info);
        Assert.Equal(string.Empty, ExportSongInfo.From(p, null!).DefaultTitle);

        p.Loop = new LoopRange { StartTick = 960, EndTick = 960 };
        ExportSongInfo none = ExportSongInfo.From(p, "曲");
        Assert.False(none.HasLoop);
        Assert.Equal(string.Empty, none.LoopLabel);
    }

    [Fact]
    public void 結果の文_曲の情報を書き込めなかったとき()
    {
        var a = new MasteringAnalysisSample();
        var plain = new MixExportResult("a", 1, a.Loud, null, null, 0, 0, 0);
        const string note = "\n曲名・作者名は書き込めませんでした（音は書き出せています）。";

        // 頼んだ × 書き込めた（判定条件・条件網羅）
        Assert.EndsWith(note, SequencerViewModel.BuildReport(plain, tagsRequested: true));
        Assert.DoesNotContain("曲名", SequencerViewModel.BuildReport(plain with { TagsWritten = true }, tagsRequested: true));
        Assert.DoesNotContain("曲名", SequencerViewModel.BuildReport(plain, tagsRequested: false));
        Assert.DoesNotContain("曲名", SequencerViewModel.BuildReport(plain));

        // マスタリングの結果の後ろにも付く
        var mastered = new MixExportResult("a", 1, a.Loud, a.Loud, new MasteringPlan(0, 0, 0, 1, -14, -1), 0, 0, 0);
        Assert.EndsWith(note, SequencerViewModel.BuildReport(mastered, tagsRequested: true));
        Assert.EndsWith("dB", SequencerViewModel.BuildReport(mastered with { TagsWritten = true }, tagsRequested: true));
    }

    /// <summary>結果の文のテスト用の解析。</summary>
    private sealed class MasteringAnalysisSample
    {
        public AudioAnalysis Loud { get; } = new(-20, -3.2, 0, 0);
    }
}

/// <summary>シーケンサーの画面から書き出すときの範囲・曲の情報（Issue #179）のテスト。</summary>
public sealed class SequencerExportRangeTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private readonly SequencerViewModel _vm;
    private ExportDialogViewModel? _seen;

    public SequencerExportRangeTests()
    {
        _vm = new SequencerViewModel(_env.CreateContext()) { ExportDialogHandler = d => Dialog(d) };
    }

    private Func<ExportDialogViewModel, bool> Dialog { get; set; } = _ => true;

    public void Dispose()
    {
        _vm.Dispose();
        _dir.Dispose();
    }

    [Fact]
    public async Task まだ保存していない曲は曲名が空_曲の小節数とループ範囲を渡す()
    {
        _vm.Document.Project.Tracks[0].Notes.Add(new NoteEvent(0, 480 * 4 * 3, 60, 100));
        _vm.Document.Project.Loop = new LoopRange { StartTick = 0, EndTick = 480 * 4 };
        Dialog = d =>
        {
            _seen = d;
            return false;
        };
        Assert.False(await _vm.ExportAudioAsync());
        Assert.NotNull(_seen);
        Assert.Equal(new ExportSongInfo(true, "1.1～2.1", 3, string.Empty), _seen!.Song);
        Assert.Equal(string.Empty, _seen.Title);
    }

    [Fact]
    public async Task 保存した曲はファイル名が曲名_範囲と曲の情報で書き出す()
    {
        _vm.Document.Project.Tracks[0].Notes.Add(new NoteEvent(0, 480 * 4 * 2, 69, 100));
        _vm.Document.MarkSaved(_dir.File("夏の歌.msproj"));
        string path = _dir.File("a.wav");
        Dialog = d =>
        {
            _seen = d;
            d.Range = d.Ranges[2];
            d.StartBar = 2;
            d.EndBar = 2;
            d.SampleRate = d.SampleRates[0];
            d.Tail = d.Tails[0];
            d.Artist = "マサ";
            return true;
        };
        _env.Dialogs.SaveResults.Enqueue(path);
        _env.Dialogs.ConfirmResults.Enqueue(false);
        Assert.True(await _vm.ExportAudioAsync());
        Assert.Equal("夏の歌", _seen!.Title);
        using (var reader = new NAudio.Wave.WaveFileReader(path))
        {
            Assert.Equal(44100, reader.WaveFormat.SampleRate);
            Assert.Equal(88200, reader.SampleCount);
        }

        using TagLib.File file = TagLib.File.Create(path);
        Assert.Equal(("夏の歌", "マサ"), (file.Tag.Title, file.Tag.FirstPerformer));
        Assert.DoesNotContain("書き込めませんでした", _vm.LastExportReport);
    }
}
