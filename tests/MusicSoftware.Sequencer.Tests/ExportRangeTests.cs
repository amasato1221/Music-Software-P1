using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>ExportRange（書き出す時間の範囲、Issue #179）のテスト。</summary>
public sealed class ExportRangeTests
{
    private const long Bar = 480 * 4;

    /// <summary>4/4・120BPM。1小節目と3小節目にノート。</summary>
    private static SequencerProject Song()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        p.Tracks[0].Notes.Add(new NoteEvent(Bar * 2, 480, 64, 100));
        return p;
    }

    [Fact]
    public void nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ExportRange.HasLoop(null!));
        Assert.Throws<ArgumentNullException>(() => ExportRange.SongBars(null!));
        Assert.Throws<ArgumentNullException>(() => ExportRange.Whole.Resolve(null!));
        Assert.Throws<ArgumentNullException>(() => ExportRange.Trim(null!, new TickRange(0, 1)));
    }

    [Fact]
    public void 決まった範囲()
    {
        Assert.Equal(ExportRangeKind.Whole, ExportRange.Whole.Kind);
        Assert.Equal(ExportRangeKind.Loop, ExportRange.Loop.Kind);
        ExportRange bars = ExportRange.Bars(9, 16);
        Assert.Equal((ExportRangeKind.Bars, 9, 16), (bars.Kind, bars.StartBar, bars.EndBar));
    }

    // HasLoop：終了＞開始 かつ 開始≧0（複数条件網羅）
    [Theory]
    [InlineData(0, 1920, true, true)]      // 真・真（オフでも範囲があれば使える）
    [InlineData(0, 1920, false, true)]
    [InlineData(960, 960, true, false)]    // 偽・真（同じ位置）
    [InlineData(960, 480, true, false)]    // 偽・真（逆さま）
    [InlineData(-480, 960, true, false)]   // 真・偽
    [InlineData(-960, -1920, true, false)] // 偽・偽
    public void ループ範囲があるか(long start, long end, bool enabled, bool expected)
    {
        SequencerProject p = Song();
        p.Loop = new LoopRange { Enabled = enabled, StartTick = start, EndTick = end };
        Assert.Equal(expected, ExportRange.HasLoop(p));
    }

    [Fact]
    public void 曲の小節数()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        Assert.Equal(1, ExportRange.SongBars(p)); // 音なし
        p.Tracks[0].Notes.Add(new NoteEvent(0, Bar, 60, 100));
        Assert.Equal(1, ExportRange.SongBars(p)); // ちょうど1小節
        p.Tracks[0].Notes.Add(new NoteEvent(Bar, 1, 60, 100));
        Assert.Equal(2, ExportRange.SongBars(p)); // 2小節目に少しだけ
        p.Tracks[0].Notes.Add(new NoteEvent(Bar * 20000, 1, 60, 100));
        Assert.Equal(ExportRange.MaxBar, ExportRange.SongBars(p)); // 上限で止める
    }

    // AreValidBars：開始≧1 かつ 終了≧開始 かつ 終了≦上限（複数条件網羅）
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(9, 16, true)]
    [InlineData(1, 9999, true)]
    [InlineData(0, 4, false)]       // 開始が偽
    [InlineData(5, 4, false)]       // 終了≧開始が偽
    [InlineData(1, 10000, false)]   // 上限が偽
    [InlineData(0, 10000, false)]   // 開始・上限が偽
    [InlineData(-1, -2, false)]     // 開始・終了≧開始が偽
    public void 小節の正しさ(int start, int end, bool expected) => Assert.Equal(expected, ExportRange.AreValidBars(start, end));

    [Fact]
    public void 当てはめ_曲全体()
    {
        SequencerProject p = Song();
        Assert.Equal(new TickRange(0, p.EndTick), ExportRange.Whole.Resolve(p));
    }

    [Fact]
    public void 当てはめ_ループ範囲()
    {
        SequencerProject p = Song();
        p.Loop = new LoopRange { Enabled = false, StartTick = 480, EndTick = 2400 };
        Assert.Equal(new TickRange(480, 2400), ExportRange.Loop.Resolve(p));
        p.Loop = new LoopRange { Enabled = true, StartTick = 2400, EndTick = 480 };
        Assert.Null(ExportRange.Loop.Resolve(p));
    }

    [Fact]
    public void 当てはめ_小節()
    {
        SequencerProject p = Song();
        Assert.Equal(new TickRange(Bar * 8, Bar * 16), ExportRange.Bars(9, 16).Resolve(p));
        Assert.Equal(new TickRange(0, Bar), ExportRange.Bars(1, 1).Resolve(p));
        Assert.Null(ExportRange.Bars(3, 2).Resolve(p));

        // 3/4 拍子では1小節が短い
        p.Numerator = 3;
        Assert.Equal(new TickRange(480 * 3, 480 * 6), ExportRange.Bars(2, 2).Resolve(p));
    }

    [Fact]
    public void 切り取り_ノート()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));      // 中（そのまま）
        p.Tracks[0].Notes.Add(new NoteEvent(1440, 960, 62, 100));   // 終わりをまたぐ（切る）
        p.Tracks[0].Notes.Add(new NoteEvent(1920, 480, 64, 100));   // 終わりちょうどから（消す）
        p.Tracks[0].Notes.Add(new NoteEvent(1440, 480, 65, 100));   // 終わりちょうどで終わる（そのまま）

        SequencerProject t = ExportRange.Trim(p, new TickRange(0, 1920));
        Assert.Equal(new[] { (0L, 480L), (1440L, 480L), (1440L, 480L) }, t.Tracks[0].Notes.Select(n => (n.StartTick, n.LengthTicks)));
        Assert.Equal(new[] { 60, 62, 65 }, t.Tracks[0].Notes.Select(n => n.Note));

        // 元の曲は変えない
        Assert.Equal(4, p.Tracks[0].Notes.Count);
        Assert.Equal(960, p.Tracks[0].Notes[1].LengthTicks);
    }

    [Fact]
    public void 切り取り_音声クリップ()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks.Add(new SequencerTrack { Name = "音声", Kind = TrackKind.Audio });
        List<AudioClipRegion> clips = p.Tracks[1].Clips;

        // 120BPM：1秒＝960ティック。範囲の終わりは 1920（2秒）
        clips.Add(new AudioClipRegion("a.wav", 0, 1.0));                                      // 中（そのまま）
        clips.Add(new AudioClipRegion("b.wav", 960, 3.0) { FadeOutSeconds = 0.5 });           // またぐ・長いフェードはそのまま
        clips.Add(new AudioClipRegion("c.wav", 1920, 1.0));                                   // 終わりから（消す）
        clips.Add(new AudioClipRegion("d.wav", 480, 4.0) { FadeInSeconds = 1.5 });            // またぐ・フェードを足して長さに収める

        SequencerProject t = ExportRange.Trim(p, new TickRange(0, 1920));
        List<AudioClipRegion> cut = t.Tracks[1].Clips;
        Assert.Equal(new[] { "a.wav", "b.wav", "d.wav" }, cut.Select(c => c.FilePath));
        Assert.Equal(1.0, cut[0].DurationSeconds, 9);
        Assert.Equal(0, cut[0].FadeOutSeconds);
        Assert.Equal(1.0, cut[1].DurationSeconds, 9);
        Assert.Equal(0.5, cut[1].FadeOutSeconds, 9);
        Assert.Equal(1.5, cut[2].DurationSeconds, 9);
        Assert.Equal(1.5, cut[2].FadeInSeconds, 9);
        Assert.Equal(0, cut[2].FadeOutSeconds, 9); // フェードインで長さを使い切っているので 0 に収まる

        // 元の曲は変えない
        Assert.Equal(4, p.Tracks[1].Clips.Count);
        Assert.Equal(3.0, p.Tracks[1].Clips[1].DurationSeconds);
    }

    [Fact]
    public void 切り取り_切ったクリップには短いフェードアウト()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks.Add(new SequencerTrack { Name = "音声", Kind = TrackKind.Audio });
        p.Tracks[1].Clips.Add(new AudioClipRegion("a.wav", 0, 5.0));
        AudioClipRegion cut = ExportRange.Trim(p, new TickRange(0, 960)).Tracks[1].Clips[0];
        Assert.Equal(1.0, cut.DurationSeconds, 9);
        Assert.Equal(ExportRange.CutFadeSeconds, cut.FadeOutSeconds, 9);
    }
}
