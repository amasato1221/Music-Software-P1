using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using static MusicSoftware.Sequencer.ViewModels.ArrangeViewModel;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>小節とティックの換算（BarTimeline）のテスト（U-Q-AR-01〜）。4/4 拍子で 1 小節 1920 ティック。</summary>
public class BarTimelineTests
{
    private const long Bar = 1920;
    private readonly BarTimeline _t = new(Bar);

    [Fact]
    public void U_Q_AR_01_作成_1未満は例外_曲の拍子から作る()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarTimeline(0));
        Assert.Throws<ArgumentNullException>(() => BarTimeline.For(null!));
        var project = new SequencerProject { Numerator = 3, Denominator = 8 };
        Assert.Equal(3 * 240, BarTimeline.For(project).TicksPerBar); // 8 分音符 3 つ
    }

    [Theory]
    [InlineData(-5, 0)]          // 0 以下は 0（判定：真）
    [InlineData(0, 0)]           // 境界
    [InlineData(1919, 0)]        // 判定：偽、小節の中
    [InlineData(1920, 1)]        // 次の小節の頭
    public void U_Q_AR_02_小節の番号(long tick, long expected) => Assert.Equal(expected, _t.BarIndexAt(tick));

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(3, 3 * Bar)]
    public void U_Q_AR_03_小節の頭_負の番号は0(long index, long expected) => Assert.Equal(expected, _t.BarStart(index));

    [Theory]
    [InlineData(-10, 0, 0)]              // 0 以下：切り上げも 0（tick <= floor が真）
    [InlineData(0, 0, 0)]                // 頭ちょうど（真）
    [InlineData(1, 0, Bar)]              // 小節の中（偽）
    [InlineData(Bar, Bar, Bar)]          // 頭ちょうど（真）
    [InlineData(Bar + 1, Bar, 2 * Bar)]  // 偽
    public void U_Q_AR_04_切り下げと切り上げ(long tick, long floor, long ceiling)
    {
        Assert.Equal(floor, _t.FloorToBar(tick));
        Assert.Equal(ceiling, _t.CeilingToBar(tick));
    }

    [Fact]
    public void U_Q_AR_05_範囲の小節_間引きは番号の倍数_1未満は1()
    {
        Assert.Equal(new[] { (0L, 0L), (1L, Bar), (2L, 2 * Bar) }, _t.BarsBetween(0, 2 * Bar).ToArray());   // 終わりに頭がある小節も含む
        Assert.Equal(new[] { (0L, 0L), (2L, 2 * Bar), (4L, 4 * Bar) }, _t.BarsBetween(Bar + 5, 5 * Bar, 2).ToArray()); // 始めは倍数に切り下げ
        Assert.Equal(new[] { (1L, Bar) }, _t.BarsBetween(Bar, Bar + 10, 0).ToArray());                        // every 0 は 1
        Assert.Equal(new[] { (1L, Bar) }, _t.BarsBetween(Bar + 1, Bar + 10).ToArray());                        // 始めの小節（切り下げ）は含む
        Assert.Empty(_t.BarsBetween(Bar + 1, Bar - 1));                                                        // 終わりが始めの小節の頭より前
    }
}

/// <summary>行と帯の作り方（ArrangeRows）のテスト（U-Q-AR-10〜）。</summary>
public class ArrangeRowsTests
{
    private const long Bar = 1920;
    private static readonly BarTimeline T = new(Bar);

    [Fact]
    public void U_Q_AR_10_ノートなしは帯なし_引数のnullは例外()
    {
        Assert.Empty(ArrangeRows.MidiRegions(Array.Empty<NoteEvent>(), T));
        Assert.Throws<ArgumentNullException>(() => ArrangeRows.MidiRegions(null!, T));
        Assert.Throws<ArgumentNullException>(() => ArrangeRows.MidiRegions(Array.Empty<NoteEvent>(), null!));
        Assert.Throws<ArgumentNullException>(() => ArrangeRows.Build(null!));
        Assert.Throws<ArgumentNullException>(() => ArrangeRows.AudioRegions(null!, new SequencerTrack()));
        Assert.Throws<ArgumentNullException>(() => ArrangeRows.AudioRegions(new SequencerProject(), null!));
    }

    [Fact]
    public void U_Q_AR_11_帯は小節の頭から頭まで_隣の小節はつなげる_丸1小節空いたら分ける()
    {
        NoteEvent[] notes =
        {
            new(2 * Bar + 100, 200, 64, 100),     // 3 小節目
            new(100, 200, 60, 100),               // 1 小節目（並びが逆でも開始順にする）
            new(Bar + 10, 100, 67, 100),          // 2 小節目：隣の小節なのでつなげる（start < end + 1小節 が真）
            new(5 * Bar, 480, 72, 100),           // 4・5 小節目が空き → 分ける（偽）
        };
        IReadOnlyList<ArrangeRegion> regions = ArrangeRows.MidiRegions(notes, T);
        Assert.Equal(2, regions.Count);
        Assert.Equal((0L, 3 * Bar), (regions[0].StartTick, regions[0].EndTick));
        Assert.Equal((5 * Bar, 6 * Bar), (regions[1].StartTick, regions[1].EndTick));
        Assert.Equal(3, regions[0].Notes.Count);
        Assert.Single(regions[1].Notes);
        Assert.Null(regions[0].Clip);
    }

    [Fact]
    public void U_Q_AR_12_長いノートは終わりを延ばす_短いノートでは縮めない_長さ0でも1小節()
    {
        NoteEvent[] notes =
        {
            new(0, 3 * Bar, 60, 100),     // 3 小節分
            new(Bar, 10, 62, 100),        // 中に収まる短いノート（Max で終わりは 3 小節のまま）
            new(5 * Bar, 0, 64, 100),     // 長さ 0
        };
        IReadOnlyList<ArrangeRegion> regions = ArrangeRows.MidiRegions(notes, T);
        Assert.Equal((0L, 3 * Bar), (regions[0].StartTick, regions[0].EndTick));
        Assert.Equal((5 * Bar, 6 * Bar), (regions[1].StartTick, regions[1].EndTick));
    }

    [Fact]
    public void U_Q_AR_13_音声はクリップごとの帯_開始順_長さ0でも1ティック()
    {
        var project = new SequencerProject { Tempo = 120 };
        var track = new SequencerTrack { Kind = TrackKind.Audio };
        track.Clips.Add(new AudioClipRegion("b.wav", 4 * Bar, 2.0));   // 120BPM で 2 秒 = 4 拍 = 1920
        track.Clips.Add(new AudioClipRegion("a.wav", 0, 0));
        IReadOnlyList<ArrangeRegion> regions = ArrangeRows.AudioRegions(project, track);
        Assert.Equal("a.wav", regions[0].Clip!.FilePath);
        Assert.Equal((0L, 1L), (regions[0].StartTick, regions[0].EndTick));
        Assert.Equal((4 * Bar, 5 * Bar), (regions[1].StartTick, regions[1].EndTick));
        Assert.Empty(regions[1].Notes);
    }

    [Fact]
    public void U_Q_AR_14_帯の中か_始まりは含み終わりは含まない()
    {
        var r = new ArrangeRegion(100, 200, Array.Empty<MiniNote>(), null);
        Assert.False(r.Contains(99.9));
        Assert.True(r.Contains(100));
        Assert.True(r.Contains(199.9));
        Assert.False(r.Contains(200));
    }

    /// <summary>
    /// 暗くする条件 Mute || (anySolo &amp;&amp; !Solo) の複数条件網羅（MCC）：
    /// (Mute, anySolo, Solo) = (F,F,F)→明 (T,F,F)→暗 (F,T,F)→暗 (F,T,T)→明 (T,T,T)→暗。
    /// </summary>
    [Fact]
    public void U_Q_AR_15_行の種類と暗くする条件()
    {
        var project = new SequencerProject();
        project.Tracks.Add(new SequencerTrack { Name = "ピアノ" });
        project.Tracks.Add(new SequencerTrack { Name = "歌", Kind = TrackKind.Audio, Mute = true });
        project.Tracks.Add(new SequencerTrack { Name = "ドラム", IsDrum = true });
        IReadOnlyList<ArrangeRow> rows = ArrangeRows.Build(project);
        Assert.Equal(new[] { 0, 1, 2 }, rows.Select(r => r.TrackIndex));
        Assert.Equal(new[] { "ピアノ", "歌", "ドラム" }, rows.Select(r => r.Name));
        Assert.Equal(new[] { false, true, false }, rows.Select(r => r.IsAudio));
        Assert.Equal(new[] { false, false, true }, rows.Select(r => r.IsDrum));
        Assert.Equal(new[] { false, true, false }, rows.Select(r => r.IsDimmed)); // ソロなし：(F,F,F) (T,F,F)

        project.Tracks[2].Solo = true;
        project.Tracks[1].Solo = true;
        rows = ArrangeRows.Build(project);
        Assert.Equal(new[] { true, true, false }, rows.Select(r => r.IsDimmed)); // (F,T,F) (T,T,T) (F,T,T)
    }
}

/// <summary>アレンジ画面の状態（ArrangeViewModel）のテスト（U-Q-AR-20〜）。</summary>
public class ArrangeViewModelTests
{
    private const long Bar = 1920;

    private static (SequencerDocument Doc, ArrangeViewModel Vm) Create()
    {
        var doc = new SequencerDocument();
        return (doc, new ArrangeViewModel(doc));
    }

    private static void AddNotes(SequencerDocument doc, int track, params NoteEvent[] notes) =>
        doc.History.Execute(new Editing.AddNotesCommand(doc.Project.Tracks[track], notes));

    [Fact]
    public void U_Q_AR_20_作成_nullは例外_空の曲は8小節_既定は全体表示()
    {
        Assert.Throws<ArgumentNullException>(() => new ArrangeViewModel(null!));
        (_, ArrangeViewModel vm) = Create();
        Assert.Equal(8 * Bar, vm.ContentTicks);   // 既定のループ（4 小節）＋4 小節 = 8 小節（最小と同じ）
        Assert.True(vm.IsFitToWidth);
        Assert.Single(vm.Rows);
        Assert.Equal(0, vm.SelectedTrackIndex);
        Assert.Equal(RulerHeight + MarkerLaneHeight + ChordLaneHeight, RowsTop);
        Assert.Equal(RulerHeight + MarkerLaneHeight, ChordLaneTop);
    }

    [Fact]
    public void U_Q_AR_21_長さは曲_ループ_コード_マーカーのいちばん後ろに4小節足して小節に切り上げ()
    {
        (SequencerDocument doc, ArrangeViewModel vm) = Create();
        doc.Project.Loop.EndTick = 0;
        AddNotes(doc, 0, new NoteEvent(10 * Bar, 100, 60, 100));          // 曲の終わり 11 小節目の途中
        Assert.Equal(15 * Bar, vm.ContentTicks);                          // 11 に切り上げ＋4
        doc.Project.Loop.EndTick = 13 * Bar;                               // ループが後ろ
        Assert.Equal(17 * Bar, vm.ContentTicks);
        doc.Project.ChordTrack.Add(new ChordRegion(19 * Bar, Bar, "C"));   // コードが後ろ
        Assert.Equal(24 * Bar, vm.ContentTicks);
        doc.Project.Markers.Add(new SongMarker(30 * Bar, "終わり"));       // マーカーが後ろ（Issue #163）
        Assert.Equal(35 * Bar, vm.ContentTicks);
    }

    [Theory]
    [InlineData(-1, 10, ArrangeArea.None)]          // 左にはみ出す
    [InlineData(10, -1, ArrangeArea.None)]          // 上にはみ出す
    [InlineData(800, 10, ArrangeArea.None)]         // 右端ちょうど
    [InlineData(10, 600, ArrangeArea.None)]         // 下端ちょうど
    [InlineData(10, 10, ArrangeArea.None)]          // ルーラーの左（行の頭の上）
    [InlineData(200, 10, ArrangeArea.Ruler)]
    [InlineData(10, 30, ArrangeArea.None)]          // マーカーの帯の左
    [InlineData(200, 30, ArrangeArea.MarkerLane)]
    [InlineData(10, 50, ArrangeArea.None)]          // コードトラックの左
    [InlineData(200, 50, ArrangeArea.ChordLane)]
    [InlineData(10, 100, ArrangeArea.Header)]
    [InlineData(200, 100, ArrangeArea.Timeline)]
    public void U_Q_AR_22_欄の判定(double x, double y, ArrangeArea expected) => Assert.Equal(expected, AreaAt(x, y, 800, 600));

    [Fact]
    public void U_Q_AR_23_欄の判定_部品が小さすぎるとどこでもない()
    {
        Assert.Equal(ArrangeArea.None, AreaAt(100, 50, HeaderWidth, 600));   // 幅が行の頭以下
        Assert.Equal(ArrangeArea.None, AreaAt(200, 10, 800, RowsTop));        // 高さがルーラー＋マーカー＋コード以下
    }

    [Fact]
    public void U_Q_AR_24_大きさ_全体表示なら幅に合わせる_幅0では合わせない()
    {
        (_, ArrangeViewModel vm) = Create();
        vm.SetViewSize(HeaderWidth, 100);         // 幅 0
        Assert.Equal(0.05, vm.PixelsPerTick);     // 変えない（ApplyFit の幅 0 の判定）
        vm.SetViewSize(HeaderWidth + 768, RowsTop + 200);
        Assert.Equal(768.0 / (8 * Bar), vm.PixelsPerTick, 9);
        Assert.Equal(768, vm.TimelineWidth);
        Assert.Equal(200, vm.RowsHeight);
        Assert.Equal(0, vm.MaxScrollTick, 6);
        vm.SetViewSize(10, 10);                    // 小さすぎても負にしない
        Assert.Equal(0, vm.TimelineWidth);
        Assert.Equal(0, vm.RowsHeight);
    }

    [Fact]
    public void U_Q_AR_25_拡大_中心の位置を保つ_上限下限_全体表示が外れる_全体表示で戻る()
    {
        (_, ArrangeViewModel vm) = Create();
        int raised = 0;
        vm.Invalidated += (_, _) => raised++;
        vm.SetViewSize(HeaderWidth + 768, 400);
        double before = vm.PixelsPerTick;
        double tickAtCenter = vm.XToTick(384);
        vm.ZoomAt(2, 384);
        Assert.False(vm.IsFitToWidth);
        Assert.Equal(before * 2, vm.PixelsPerTick, 9);
        Assert.Equal(tickAtCenter, vm.XToTick(384), 6);
        vm.ZoomAt(1e9, 0);
        Assert.Equal(MaxPixelsPerTick, vm.PixelsPerTick);
        vm.ZoomAt(1e-9, 0);
        Assert.Equal(MinPixelsPerTick, vm.PixelsPerTick);
        vm.FitToWidth();
        Assert.True(vm.IsFitToWidth);
        Assert.Equal(before, vm.PixelsPerTick, 9);
        Assert.Equal(0, vm.ScrollTick);
        Assert.True(raised >= 4);
    }

    [Fact]
    public void U_Q_AR_26_横スクロール_範囲内に丸める_変わったときだけ通知_全体表示が外れる()
    {
        (_, ArrangeViewModel vm) = Create();
        vm.SetViewSize(HeaderWidth + 768, 400);
        vm.ZoomAt(4, 0);                         // 見えている長さは 2 小節
        Assert.Equal(6 * Bar, vm.MaxScrollTick, 6);
        vm.FitToWidth();
        vm.ZoomAt(4, 0);
        int raised = 0;
        vm.Invalidated += (_, _) => raised++;
        vm.ScrollTick = 0;                       // 同じ値：通知しない
        Assert.Equal(0, raised);
        vm.ScrollTick = 1e9;
        Assert.Equal(vm.MaxScrollTick, vm.ScrollTick);
        vm.ScrollTick = -5;
        Assert.Equal(0, vm.ScrollTick);
        Assert.Equal(2, raised);
        Assert.False(vm.IsFitToWidth);
        Assert.Equal(2 * Bar, vm.VisibleTicks, 6);
    }

    [Fact]
    public void U_Q_AR_27_縦スクロール_行が見えている高さより多いときだけ()
    {
        (SequencerDocument doc, ArrangeViewModel vm) = Create();
        vm.SetViewSize(800, RowsTop + (RowHeight * 2));
        vm.TopOffset = 100;
        Assert.Equal(0, vm.TopOffset);           // 1 行だけ：最大 0
        for (int i = 0; i < 4; i++)
        {
            doc.Project.Tracks.Add(new SequencerTrack());
        }

        vm.Invalidate();
        Assert.Equal(5 * RowHeight, vm.ContentHeight);
        Assert.Equal(3 * RowHeight, vm.MaxTopOffset);
        int raised = 0;
        vm.Invalidated += (_, _) => raised++;
        vm.TopOffset = 1e6;
        Assert.Equal(3 * RowHeight, vm.TopOffset);
        vm.TopOffset = 3 * RowHeight;            // 同じ値：通知しない
        Assert.Equal(1, raised);
        Assert.Equal(-RowHeight, vm.RowTop(2));  // 3 行分スクロール
    }

    [Fact]
    public void U_Q_AR_28_行の番号_上は負_行がない所はマイナス1_スクロール分ずらす()
    {
        (SequencerDocument doc, ArrangeViewModel vm) = Create();
        doc.Project.Tracks.Add(new SequencerTrack());
        doc.Project.Tracks.Add(new SequencerTrack());
        vm.Invalidate();
        vm.SetViewSize(800, RowsTop + RowHeight);
        Assert.Equal(-1, vm.RowAt(-0.1));
        Assert.Equal(0, vm.RowAt(0));
        Assert.Equal(1, vm.RowAt(RowHeight));
        Assert.Equal(-1, vm.RowAt(RowHeight * 3));
        vm.TopOffset = RowHeight;
        Assert.Equal(1, vm.RowAt(0));
    }

    [Fact]
    public void U_Q_AR_29_帯の当たり_行の範囲外はnull()
    {
        (SequencerDocument doc, ArrangeViewModel vm) = Create();
        AddNotes(doc, 0, new NoteEvent(Bar, 100, 60, 100));
        vm.SetViewSize(HeaderWidth + 768, 400);  // 1 小節 = 96 ピクセル
        Assert.Null(vm.RegionAt(-1, 100));
        Assert.Null(vm.RegionAt(1, 100));
        Assert.Null(vm.RegionAt(0, 50));         // 1 小節目は空
        Assert.Equal(Bar, vm.RegionAt(0, 100)!.StartTick);
    }

    [Fact]
    public void U_Q_AR_30_当たり判定_欄ごと()
    {
        (SequencerDocument doc, ArrangeViewModel vm) = Create();
        AddNotes(doc, 0, new NoteEvent(0, 100, 60, 100));
        vm.SetViewSize(HeaderWidth + 768, 400);
        Assert.Equal(new ArrangeHit(ArrangeArea.Ruler, -1, null), vm.HitTest(HeaderWidth + 10, 5, HeaderWidth + 768, 400));
        Assert.Equal(new ArrangeHit(ArrangeArea.None, -1, null), vm.HitTest(HeaderWidth + 10, RowsTop + (RowHeight * 3), HeaderWidth + 768, 400)); // 行がない
        ArrangeHit header = vm.HitTest(10, RowsTop + 5, HeaderWidth + 768, 400);
        Assert.Equal((ArrangeArea.Header, 0), (header.Area, header.Row));
        Assert.Null(header.Region);                                     // 行の頭では帯を調べない
        ArrangeHit timeline = vm.HitTest(HeaderWidth + 10, RowsTop + 5, HeaderWidth + 768, 400);
        Assert.Equal((ArrangeArea.Timeline, 0), (timeline.Area, timeline.Row));
        Assert.NotNull(timeline.Region);
    }

    /// <summary>
    /// ホイールの分岐：量 0（dx=0 かつ dy=0 の MCC：(T,T)→何もしない (F,T)/(T,F)→する）、Ctrl、Shift、横の動きが大きい、縦。
    /// </summary>
    [Fact]
    public void U_Q_AR_31_ホイール_拡大_横_縦()
    {
        (SequencerDocument doc, ArrangeViewModel vm) = Create();
        for (int i = 0; i < 5; i++)
        {
            doc.Project.Tracks.Add(new SequencerTrack());
        }

        vm.Invalidate();
        vm.SetViewSize(HeaderWidth + 768, RowsTop + (RowHeight * 2));
        Assert.False(vm.Wheel(false, false, 0, 0, 0));

        double ppt = vm.PixelsPerTick;
        Assert.True(vm.Wheel(true, false, 0, 1, 0));            // Ctrl＋上：拡大
        Assert.Equal(ppt * 1.25, vm.PixelsPerTick, 9);
        Assert.True(vm.Wheel(true, false, -1, 0, 0));           // Ctrl＋横（dy=0 なので dx を使う）：縮小
        Assert.Equal(ppt, vm.PixelsPerTick, 9);
        vm.ZoomAt(4, 0);

        double visible = vm.VisibleTicks;
        Assert.True(vm.Wheel(false, true, 0, -1, 0));           // Shift＋下：後ろへ
        Assert.Equal(visible / 10, vm.ScrollTick, 6);
        Assert.True(vm.Wheel(false, true, 1, 0, 0));            // Shift＋横：dy=0 なので dx で前へ
        Assert.Equal(0, vm.ScrollTick, 6);
        Assert.True(vm.Wheel(false, false, -2, 1, 0));          // 横の動きが大きい：dx で後ろへ
        Assert.Equal(visible / 5, vm.ScrollTick, 6);

        Assert.True(vm.Wheel(false, false, 0, -1, 0));          // 縦：下の行へ
        Assert.Equal(RowHeight, vm.TopOffset);
        Assert.True(vm.Wheel(false, false, 0.5, 1, 0));         // 縦の方が大きい：上の行へ
        Assert.Equal(0, vm.TopOffset);
    }

    [Fact]
    public void U_Q_AR_32_再生位置の追従_全体表示中と幅0はしない_見えていればしない_外ならその位置へ()
    {
        (_, ArrangeViewModel vm) = Create();
        Assert.False(vm.FollowPlayhead(5 * Bar));               // 全体表示中
        vm.ZoomAt(2, 0);
        Assert.False(vm.FollowPlayhead(5 * Bar));               // 幅 0
        vm.SetViewSize(HeaderWidth + 192, 400);                 // 拡大中のまま、見えているのは 2 小節分
        Assert.False(vm.FollowPlayhead(Bar));                   // 見えている
        Assert.True(vm.FollowPlayhead(5 * Bar));                // 右の外
        Assert.Equal(5 * Bar, vm.ScrollTick);
        Assert.True(vm.FollowPlayhead(0));                      // 左の外
        Assert.Equal(0, vm.ScrollTick);
    }

    [Fact]
    public void U_Q_AR_33_拍に丸める_0より前は0()
    {
        (_, ArrangeViewModel vm) = Create();
        vm.SetViewSize(HeaderWidth + 768, 400);                 // 1 拍 = 24 ピクセル
        Assert.Equal(0, vm.SnapToBeat(-50));
        Assert.Equal(0, vm.SnapToBeat(11));
        Assert.Equal(480, vm.SnapToBeat(12));                   // 半分は切り上げ
        Assert.Equal(960, vm.SnapToBeat(50));
    }

    [Fact]
    public void U_Q_AR_34_小節番号の間引き()
    {
        (_, ArrangeViewModel vm) = Create();
        vm.SetViewSize(HeaderWidth + 768, 400);                 // 1 小節 96 ピクセル
        Assert.Equal(1, vm.LabelEvery());
        Assert.Equal(2, vm.LabelEvery(100));
        Assert.Equal(1, vm.LabelEvery(0));                      // 最低 1
    }

    [Fact]
    public void U_Q_AR_35_行を選ぶ_範囲外は何もしない()
    {
        (SequencerDocument doc, ArrangeViewModel vm) = Create();
        doc.Project.Tracks.Add(new SequencerTrack());
        vm.Invalidate();
        int raised = 0;
        vm.Invalidated += (_, _) => raised++;
        Assert.False(vm.SelectRow(-1));
        Assert.False(vm.SelectRow(2));
        Assert.True(vm.SelectRow(1));
        Assert.Equal(1, doc.SelectedTrackIndex);
        Assert.Equal(1, vm.SelectedTrackIndex);
        Assert.Equal(1, raised);                                 // 選択が変わったので描き直す
    }

    [Fact]
    public void U_Q_AR_36_データが変わると行を作り直す_全体表示中は幅に合わせ直す_拡大中は保つ()
    {
        (SequencerDocument doc, ArrangeViewModel vm) = Create();
        vm.SetViewSize(HeaderWidth + 768, 400);
        IReadOnlyList<ArrangeRow> before = vm.Rows;
        AddNotes(doc, 0, new NoteEvent(20 * Bar, 100, 60, 100));    // Document.Changed
        Assert.NotSame(before, vm.Rows);
        Assert.Equal(768.0 / (25 * Bar), vm.PixelsPerTick, 9);
        vm.ZoomAt(2, 0);
        double zoomed = vm.PixelsPerTick;
        doc.History.Undo();
        Assert.Equal(zoomed, vm.PixelsPerTick, 9);                  // 拡大中は保つ
        Assert.Empty(vm.Rows[0].Regions);
    }

    [Fact]
    public void U_Q_AR_37_曲を読み込むと全体表示と縦スクロールを戻す()
    {
        (SequencerDocument doc, ArrangeViewModel vm) = Create();
        var project = SequencerProject.CreateDefault();
        for (int i = 0; i < 5; i++)
        {
            project.Tracks.Add(new SequencerTrack());
        }

        doc.Load(project, null);
        vm.SetViewSize(HeaderWidth + 768, RowsTop + RowHeight);
        vm.ZoomAt(3, 0);
        vm.TopOffset = RowHeight * 2;
        doc.Load(SequencerProject.CreateDefault(), null);
        Assert.True(vm.IsFitToWidth);
        Assert.Equal(0, vm.TopOffset);
        Assert.Single(vm.Rows);
    }
}

/// <summary>シーケンサー画面でのアレンジ表示の切り替え・ピアノロールを開く・全画面の対象外（U-Q-AR-40〜）。</summary>
public sealed class SequencerArrangeTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    [Fact]
    public void U_Q_AR_40_表示の切り替え_選ぶとアレンジ_外すとピアノロール_ほかの表示では外しても変えない()
    {
        var changed = new List<string?>();
        Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(Vm.IsArrangeView);
        Vm.IsArrangeView = true;
        Assert.Equal(SequencerViewKind.Arrange, Vm.View);
        Assert.True(Vm.IsArrangeView);
        Assert.False(Vm.IsPianoRollView || Vm.IsStepView || Vm.IsMixerView);
        Assert.Contains(nameof(SequencerViewModel.IsArrangeView), changed);
        Vm.IsArrangeView = false;
        Assert.Equal(SequencerViewKind.PianoRoll, Vm.View);
        Vm.IsMixerView = true;
        Vm.IsArrangeView = false;                                  // アレンジ表示中でない：変えない
        Assert.Equal(SequencerViewKind.Mixer, Vm.View);
    }

    /// <summary>全画面にできる表示：ピアノロール・チャンネルラックだけ（ミキサー・アレンジは対象外）。</summary>
    [Theory]
    [InlineData(SequencerViewKind.PianoRoll, true)]
    [InlineData(SequencerViewKind.Steps, true)]
    [InlineData(SequencerViewKind.Mixer, false)]
    [InlineData(SequencerViewKind.Arrange, false)]
    public void U_Q_AR_41_全画面にできる表示(SequencerViewKind view, bool expected)
    {
        Vm.View = view;
        Assert.Equal(expected, Vm.CanUseFullScreen);
        Assert.Equal(expected, Vm.ToggleFullScreenCommand.CanExecute(null));
        Assert.Equal(expected, Vm.ToggleFullScreen());
        Assert.Equal(expected, Vm.IsFullScreen);
    }

    [Fact]
    public void U_Q_AR_42_全画面中にアレンジへ切り替えると全画面を終える()
    {
        Assert.True(Vm.ToggleFullScreen());
        Vm.IsArrangeView = true;
        Assert.False(Vm.IsFullScreen);
    }

    [Fact]
    public void U_Q_AR_43_ピアノロールを開く_トラックを選んで帯の始まりへ_範囲外は何もしない()
    {
        Vm.AddTrackCommand.Execute(null);
        Vm.IsArrangeView = true;
        Assert.False(Vm.OpenInPianoRoll(-1, 0));
        Assert.False(Vm.OpenInPianoRoll(2, 0));
        Assert.True(Vm.IsArrangeView);
        Assert.True(Vm.OpenInPianoRoll(1, 4 * 1920));
        Assert.True(Vm.IsPianoRollView);
        Assert.Equal(1, Vm.Document.SelectedTrackIndex);
        Assert.Same(Vm.Tracks[1], Vm.SelectedTrack);
        Assert.Equal(4 * 1920, Vm.PianoRoll.ScrollTick);
        Assert.True(Vm.OpenInPianoRoll(0, -10));                  // 負の位置は 0
        Assert.Equal(0, Vm.PianoRoll.ScrollTick);
    }

    [Fact]
    public void U_Q_AR_44_全体を表示のボタン_ミュートとソロで行を暗くする()
    {
        Vm.Arrange.SetViewSize(ArrangeViewModel.HeaderWidth + 768, 400);
        Vm.Arrange.ZoomAt(2, 0);
        Vm.FitArrangeCommand.Execute(null);
        Assert.True(Vm.Arrange.IsFitToWidth);

        Assert.False(Vm.Arrange.Rows[0].IsDimmed);
        Vm.Tracks[0].Mute = true;                                 // 履歴に残る変更 → 行を作り直す
        Assert.True(Vm.Arrange.Rows[0].IsDimmed);
        Vm.Tracks[0].Mute = false;
        Vm.AddTrackCommand.Execute(null);
        Vm.Tracks[1].Solo = true;
        Assert.True(Vm.Arrange.Rows[0].IsDimmed);
        Assert.False(Vm.Arrange.Rows[1].IsDimmed);
    }
}
