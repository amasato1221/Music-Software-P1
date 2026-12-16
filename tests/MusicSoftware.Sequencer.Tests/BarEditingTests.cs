using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>小節の挿入・削除・くり返し・写し・貼り付けとマーカーのロジックのテスト（Issue #163、U-Q-BE-xx）。</summary>
public class BarEditingTests
{
    /// <summary>4/4・120 BPM の 1 小節（1920 ティック＝2 秒）</summary>
    private const long Bar = 1920;

    /// <summary>MIDI トラック 1 本と音声トラック 1 本の曲。</summary>
    private static SequencerProject NewProject()
    {
        var project = new SequencerProject();
        project.Tracks.Add(new SequencerTrack { Name = "MIDI" });
        project.Tracks.Add(new SequencerTrack { Name = "音声", Kind = TrackKind.Audio });
        return project;
    }

    private static AudioClipRegion Clip(long start, double seconds) =>
        new("/a.wav", start, seconds) { FadeInSeconds = 0.25, FadeOutSeconds = 0.25, GainDb = -3 };

    // ───────── 区間 ─────────

    [Theory]
    [InlineData(4, 5, 1, "5 小節目")]
    [InlineData(4, 8, 4, "5～8 小節目")]
    public void U_Q_BE_01_区間の小節数と表し方(long start, long end, long bars, string text)
    {
        var section = new BarSection(start, end);
        Assert.Equal(bars, section.Bars);
        Assert.Equal(text, section.Text);
    }

    [Theory]
    [InlineData(0, 0, null, null)]            // 範囲がない（同じ位置）
    [InlineData(100, 50, null, null)]         // 範囲がない（逆）
    [InlineData(1920, 3840, 1L, 2L)]          // 小節の頭ちょうど
    [InlineData(2000, 3900, 1L, 3L)]          // 始めは切り下げ、終わりは切り上げ
    [InlineData(10, 20, 0L, 1L)]              // 1 小節の中
    public void U_Q_BE_02_ループ範囲から区間(long start, long end, long? startBar, long? endBar)
    {
        SequencerProject project = NewProject();
        project.Loop = new LoopRange { StartTick = start, EndTick = end };
        BarSection? section = BarEditing.SectionFromLoop(project);
        Assert.Equal(startBar is null ? null : new BarSection(startBar.Value, endBar!.Value), section);
    }

    [Theory]
    [InlineData(false, 100, 0L, 3L)]           // マーカーなし：曲の頭から終わり（切り上げ）まで
    [InlineData(true, 100, 0L, 2L)]            // 最初のマーカーより前：頭から最初のマーカーまで
    [InlineData(true, 3840, 2L, 4L)]           // マーカーの位置ちょうど：そのマーカーから次のマーカーまで
    [InlineData(true, 9000, 4L, 5L)]           // 最後のマーカーの後：曲の終わりまで（8 小節目の頭 7680 から 9000 は 5 小節目まで）
    public void U_Q_BE_03_マーカーの間の区間(bool markers, long tick, long startBar, long endBar)
    {
        SequencerProject project = NewProject();
        project.Tracks[0].Notes.Add(new NoteEvent(0, (2 * Bar) + 100, 60, 100)); // 終わりは 3 小節目の途中
        if (markers)
        {
            project.Markers.Add(new SongMarker(2 * Bar, "A"));
            project.Markers.Add(new SongMarker(4 * Bar, "B"));
            project.Tracks[0].Notes.Add(new NoteEvent(4 * Bar, 100, 60, 100));
        }

        Assert.Equal(new BarSection(startBar, endBar), BarEditing.SectionBetweenMarkers(project, tick));
    }

    [Fact]
    public void U_Q_BE_04_曲の終わりより後でマーカーもなければ区間なし()
    {
        SequencerProject project = NewProject();
        project.Markers.Add(new SongMarker(2 * Bar, "A"));
        project.Tracks[0].Notes.Add(new NoteEvent(0, 100, 60, 100));
        Assert.Null(BarEditing.SectionBetweenMarkers(project, 3 * Bar)); // A（3 小節目）の後、曲は 1 小節目で終わる
    }

    // ───────── 位置の計算 ─────────

    [Theory]
    [InlineData(100, 100)]   // 区間の前
    [InlineData(1920, 1920)] // 区間の頭ちょうど
    [InlineData(2000, 1920)] // 区間の中 → 区間の頭
    [InlineData(3840, 1920)] // 区間の終わりちょうど → 詰める
    [InlineData(4000, 2080)] // 区間の後
    public void U_Q_BE_05_区間を消したときの位置(long tick, long expected) =>
        Assert.Equal(expected, BarEditing.DeletePoint(tick, Bar, 2 * Bar));

    [Theory]
    [InlineData(0, 1000, 0L, 1000L)]        // 区間の前で終わる
    [InlineData(0, 1920, 0L, 1920L)]        // 区間の頭で終わる
    [InlineData(1000, 2500, 1000L, 920L)]   // 頭をまたぐ → 区間の頭で短くする
    [InlineData(2000, 3000, null, null)]    // 区間の中 → 消える
    [InlineData(1920, 3840, null, null)]    // 区間ちょうど → 消える
    [InlineData(3000, 4000, 1920L, 160L)]   // 終わりをまたぐ → 区間の頭から残りだけ
    [InlineData(1000, 5000, 1000L, 2080L)]  // 区間をまたぐ → 区間の分だけ短くする
    [InlineData(4000, 4500, 2080L, 500L)]   // 区間の後 → 詰める
    public void U_Q_BE_06_区間を消したときのノートの位置と長さ(long start, long end, long? newStart, long? length)
    {
        (long Start, long Length)? span = BarEditing.DeleteSpan(start, end, Bar, 2 * Bar);
        Assert.Equal(newStart is null ? null : (newStart.Value, length!.Value), span);
    }

    [Fact]
    public void U_Q_BE_07_クリップの切り出しとフェード()
    {
        var state = new AudioClipState(0, 1, 4, 0.5, 0.5, -3);

        // 頭から終わりまで：フェードはそのまま
        Assert.Equal(state, BarEditing.Slice(state, 0, 4));

        // 頭だけ：フェードインは長さに収め、フェードアウトはなくす
        Assert.Equal(new AudioClipState(0, 1, 0.3, 0.3, 0, -3), BarEditing.Slice(state, 0, 0.3));

        // 終わりだけ：フェードインはなくし、フェードアウトは残す
        Assert.Equal(new AudioClipState(0, 3, 2, 0, 0.5, -3), BarEditing.Slice(state, 2, 4));

        // 頭から終わりまでだが短い：フェードアウトはフェードインの残りに収める
        var shortState = new AudioClipState(0, 0, 1, 0.5, 0.75, 0);
        Assert.Equal(new AudioClipState(0, 0, 1, 0.5, 0.5, 0), BarEditing.Slice(shortState, 0, 1));

        // 真ん中：両方なくす
        Assert.Equal(new AudioClipState(0, 2, 1, 0, 0, -3), BarEditing.Slice(state, 1, 2));
    }

    [Fact]
    public void U_Q_BE_08_オートメーションの左右の値()
    {
        var points = new List<AutomationPoint> { new(100, 0.2), new(200, 0.6), new(200, 0.9), new(300, 0.5) };
        Assert.Equal(0.2, BarEditing.LeftValue(points, 50));            // 最初の点より前
        Assert.Equal(0.2, BarEditing.LeftValue(points, 100));           // 最初の点ちょうど
        Assert.Equal(0.4, BarEditing.LeftValue(points, 150), 9);        // 間（直線）
        Assert.Equal(0.6, BarEditing.LeftValue(points, 200), 9);        // 段差：前の値
        Assert.Equal(0.5, BarEditing.LeftValue(points, 400));           // 最後の点より後
        Assert.Equal(0.9, BarEditing.RightValue(points, 200));          // 段差：後の値
        Assert.Equal(0.7, BarEditing.RightValue(points, 250), 9);
    }

    // ───────── 空の小節を入れる ─────────

    [Fact]
    public void U_Q_BE_10_空の小節を入れると後ろがずれる()
    {
        SequencerProject project = NewProject();
        SequencerTrack midi = project.Tracks[0];
        var before = new NoteEvent(0, 480, 60, 100);
        var crossing = new NoteEvent(Bar - 480, 960, 62, 100);
        var at = new NoteEvent(Bar, 480, 64, 100);
        var after = new NoteEvent(3 * Bar, 480, 65, 100);
        midi.Notes.AddRange(new[] { before, crossing, at, after });
        project.ChordTrack.Add(new ChordRegion(0, 2 * Bar, "C"));
        project.ChordTrack.Add(new ChordRegion(2 * Bar, Bar, "G"));
        project.Markers.Add(new SongMarker(0, "頭"));
        project.Markers.Add(new SongMarker(Bar, "A"));
        project.Loop = new LoopRange { StartTick = Bar, EndTick = 3 * Bar, Enabled = true };

        BarEditing.InsertEmpty(project, new BarSection(1, 3)); // 2～3 小節目の前に 2 小節

        Assert.Equal(new long[] { 0, Bar - 480, 3 * Bar, 5 * Bar }, midi.Notes.Select(n => n.StartTick));
        Assert.Equal(480, crossing.LengthTicks); // 境目で短くする
        Assert.Same(at, midi.Notes[2]);          // もの自体は同じ
        Assert.Equal(new[] { (0L, Bar, "C"), (4 * Bar, Bar, "G") }, project.ChordTrack.Select(c => (c.StartTick, c.LengthTicks, c.Name)));
        Assert.Equal(new[] { 0L, 3 * Bar }, project.Markers.Select(m => m.Tick));
        Assert.Equal((3 * Bar, 5 * Bar, true), (project.Loop.StartTick, project.Loop.EndTick, project.Loop.Enabled));
        Assert.Empty(project.TempoChanges);
        Assert.Empty(project.MeterChanges);
    }

    [Fact]
    public void U_Q_BE_11_ループの終わりが入れる位置ちょうどならずらさない()
    {
        SequencerProject project = NewProject();
        project.Loop = new LoopRange { StartTick = 0, EndTick = Bar };
        BarEditing.Repeat(project, new BarSection(0, 1));
        Assert.Equal((0L, Bar), (project.Loop.StartTick, project.Loop.EndTick));
    }

    [Fact]
    public void U_Q_BE_12_入れる位置をまたぐクリップは分ける()
    {
        SequencerProject project = NewProject();
        SequencerTrack audio = project.Tracks[1];
        AudioClipRegion before = Clip(0, 1);              // 0～1 秒（1 小節目の中で終わる）
        AudioClipRegion endsAt = Clip(Bar / 2, 1);        // 1 秒から 2 秒ちょうど（入れる位置で終わる）
        AudioClipRegion crossing = Clip(Bar / 2, 3);      // 1 秒から 4 秒（入れる位置をまたぐ）
        AudioClipRegion after = Clip(2 * Bar, 1);
        audio.Clips.AddRange(new[] { before, endsAt, crossing, after });

        BarEditing.InsertEmpty(project, new BarSection(1, 2)); // 2 小節目の前に 1 小節

        Assert.Equal(5, audio.Clips.Count);
        Assert.Equal(new AudioClipState(0, 0, 1, 0.25, 0.25, -3), before.State);
        Assert.Equal(new AudioClipState(Bar / 2, 0, 1, 0.25, 0.25, -3), endsAt.State);
        Assert.Equal(new AudioClipState(Bar / 2, 0, 1, 0.25, 0, -3), crossing.State);
        AudioClipRegion right = audio.Clips[3];
        Assert.NotSame(crossing, right);
        Assert.Equal(new AudioClipState(2 * Bar, 1, 2, 0, 0.25, -3), right.State);
        Assert.Equal("/a.wav", right.FilePath);
        Assert.Equal(3 * Bar, after.StartTick);
    }

    [Fact]
    public void U_Q_BE_13_入れる位置の前後でオートメーションの形を変えない()
    {
        SequencerProject project = NewProject();
        var lane = new AutomationLane("track.volume") { Points = { new(0, 0), new(2 * Bar, 1) } };
        var emptyLane = new AutomationLane("track.pan");
        project.Tracks[0].Automation.AddRange(new[] { lane, emptyLane });

        BarEditing.InsertEmpty(project, new BarSection(1, 2));

        Assert.Equal(new AutomationPoint[] { new(0, 0), new(Bar, 0.5), new(2 * Bar, 0.5), new(3 * Bar, 1) }, lane.Points);
        Assert.Empty(emptyLane.Points);
    }

    // ───────── くり返し・写し ─────────

    /// <summary>元のテンポ 60 で曲のテンポに合わせるクリップ（曲は 120 BPM なので 1 小節＝ファイルの 4 秒）。</summary>
    private static AudioClipRegion SyncedClip(long start, double seconds)
    {
        AudioClipRegion clip = Clip(start, seconds);
        clip.SourceTempo = 60;
        clip.FollowTempo = true;
        return clip;
    }

    [Fact]
    public void U_Q_BE_14_曲のテンポに合わせるクリップは元のテンポの秒で分ける()
    {
        SequencerProject project = NewProject();
        SequencerTrack audio = project.Tracks[1];
        AudioClipRegion synced = SyncedClip(0, 6);        // 1 小節半（ファイルの 0～6 秒）

        audio.Clips.Add(synced);
        BarEditing.InsertEmpty(project, new BarSection(1, 2));

        Assert.Equal(2, audio.Clips.Count);
        Assert.Equal(new AudioClipState(0, 0, 4, 0.25, 0, -3), synced.State);
        AudioClipRegion right = audio.Clips[1];
        Assert.Equal(new AudioClipState(2 * Bar, 4, 2, 0, 0.25, -3), right.State);
        Assert.True(right.IsTempoSynced);
        Assert.Equal(60, right.SourceTempo);
    }

    [Fact]
    public void U_Q_BE_27_曲のテンポに合わせるクリップの写しは元のテンポの秒で切る()
    {
        SequencerProject project = NewProject();
        project.Tracks[1].Clips.Add(SyncedClip(0, 6));

        BarBlock block = BarEditing.Copy(project, new BarSection(1, 2));

        AudioClipRegion copy = Assert.Single(block.Tracks[1].Clips);
        Assert.Equal(new AudioClipState(0, 4, 2, 0, 0.25, -3), copy.State);
        Assert.True(copy.IsTempoSynced);
    }

    [Fact]
    public void U_Q_BE_36_曲のテンポに合わせるクリップは元のテンポの秒で消す()
    {
        SequencerProject project = NewProject();
        SequencerTrack audio = project.Tracks[1];
        AudioClipRegion synced = SyncedClip(0, 6);
        audio.Clips.Add(synced);

        BarEditing.Delete(project, new BarSection(0, 1));

        Assert.Same(synced, Assert.Single(audio.Clips));
        Assert.Equal(new AudioClipState(0, 4, 2, 0, 0.25, -3), synced.State);
    }

    [Fact]
    public void U_Q_BE_20_区間を写す()
    {
        SequencerProject project = NewProject();
        project.TempoChanges.Add(new TempoChange(Bar + 960, 90));   // 区間の中
        project.TempoChanges.Add(new TempoChange(3 * Bar, 140));    // 区間の終わりちょうど（含めない）
        project.MeterChanges.Add(new MeterChange(2, 3, 4));         // 区間の中（3 小節目から 3/4）
        project.MeterChanges.Add(new MeterChange(4, 4, 4));
        SequencerTrack midi = project.Tracks[0];
        midi.Notes.Add(new NoteEvent(Bar - 100, 300, 60, 100));      // 区間の前で始まる（写さない）
        midi.Notes.Add(new NoteEvent(Bar, 480, 62, 90) { TabString = 2 });
        midi.Notes.Add(new NoteEvent(Bar + 1920 + 1000, 2000, 64, 100)); // 区間の終わりをまたぐ（3 小節目は 3/4 で 1440、区間の終わりは 1920+1920+1440=5280）
        midi.Automation.Add(new AutomationLane("track.volume") { Points = { new(0, 0), new(Bar + 100, 0.4), new(10000, 1) } });
        midi.Automation.Add(new AutomationLane("track.pan"));
        project.Tracks[1].Clips.Add(Clip(Bar / 2, 3)); // 1 秒～4 秒。区間は 2 秒から
        project.ChordTrack.Add(new ChordRegion(0, 500, "F"));         // 区間の前で終わる（写さない）
        project.ChordTrack.Add(new ChordRegion(0, 2 * Bar, "Am"));
        project.ChordTrack.Add(new ChordRegion(6000, 100, "G"));      // 区間の後（写さない）
        project.Markers.Add(new SongMarker(Bar, "A"));
        project.Markers.Add(new SongMarker(5280, "B")); // 区間の終わり（含めない）

        BarBlock block = BarEditing.Copy(project, new BarSection(1, 3));

        Assert.Equal(2, block.Bars);
        Assert.Equal(Bar + 1440, block.LengthTicks);
        Assert.Equal((4, 4), block.StartMeter);
        Assert.Equal(new[] { (1, 3, 4) }, block.Meters.Select(m => (m.BarIndex, m.Numerator, m.Denominator)));
        Assert.Equal(120, block.StartTempo);
        Assert.Equal(new[] { (960L, 90.0) }, block.Tempos.Select(t => (t.Tick, t.Bpm)));
        Assert.Equal(2, block.Tracks.Count);
        Assert.Equal(new[] { (0L, 480L, 62), (2920L, 440L, 64) }, block.Tracks[0].Notes.Select(n => (n.StartTick, n.LengthTicks, n.Note)));
        Assert.Equal(2, block.Tracks[0].Notes[0].TabString);
        Assert.Equal(90, block.Tracks[0].Notes[0].Velocity);
        List<AutomationPoint> volume = block.Tracks[0].Lanes["track.volume"];
        Assert.Equal(3, volume.Count);
        Assert.Equal((0L, 100L, 3360L), (volume[0].Tick, volume[1].Tick, volume[2].Tick));
        Assert.Equal(0.4 * 1920 / 2020, volume[0].Value, 9);                   // 区間の頭：0→0.4 の直線上
        Assert.Equal(0.4, volume[1].Value, 9);
        Assert.Equal(0.4 + (0.6 * 3260 / 7980), volume[2].Value, 9);          // 区間の終わり：0.4→1 の直線上
        Assert.False(block.Tracks[0].Lanes.ContainsKey("track.pan")); // 点のないレーンは写さない
        AudioClipRegion clip = Assert.Single(block.Tracks[1].Clips);
        Assert.Equal(0, clip.StartTick);
        Assert.Equal(1, clip.OffsetSeconds, 9);
        Assert.Equal(2, clip.DurationSeconds, 9);
        Assert.Equal(new[] { (0L, Bar, "Am") }, block.Chords.Select(c => (c.StartTick, c.LengthTicks, c.Name)));
        Assert.Equal(new[] { (0L, "A") }, block.Markers.Select(m => (m.Tick, m.Name)));
        Assert.False(block.IsEmpty);
    }

    [Fact]
    public void U_Q_BE_21_写しの空かどうかと中身を除いた写し()
    {
        SequencerProject project = NewProject();
        BarBlock empty = BarEditing.Copy(project, new BarSection(0, 1));
        Assert.True(empty.IsEmpty);
        Assert.True(empty.Tracks[0].IsEmpty);

        // 1 つでもあれば空でない（ノート・クリップ・レーン・コード・マーカー）
        var cases = new Action<SequencerProject>[]
        {
            p => p.Tracks[0].Notes.Add(new NoteEvent(0, 10, 60, 100)),
            p => p.Tracks[1].Clips.Add(Clip(0, 1)),
            p => p.Tracks[0].Automation.Add(new AutomationLane("track.volume") { Points = { new(0, 1) } }),
            p => p.ChordTrack.Add(new ChordRegion(0, 10, "C")),
            p => p.Markers.Add(new SongMarker(0, "A")),
        };
        foreach (Action<SequencerProject> add in cases)
        {
            SequencerProject p = NewProject();
            p.TempoChanges.Add(new TempoChange(100, 100));
            add(p);
            BarBlock block = BarEditing.Copy(p, new BarSection(0, 1));
            Assert.False(block.IsEmpty);
            BarBlock bare = block.WithoutContent();
            Assert.True(bare.IsEmpty);
            Assert.Empty(bare.Tracks);
            Assert.Equal((block.Bars, block.LengthTicks, block.StartMeter, block.StartTempo), (bare.Bars, bare.LengthTicks, bare.StartMeter, bare.StartTempo));
            Assert.Same(block.Tempos, bare.Tempos);
            Assert.Same(block.Meters, bare.Meters);
        }
    }

    [Fact]
    public void U_Q_BE_22_区間をくり返すと拍子とテンポも入り後ろは元に戻る()
    {
        SequencerProject project = NewProject();
        project.Tempo = 100;
        project.TempoChanges.Add(new TempoChange(Bar, 150));   // 2 小節目から 150
        long third = Bar + 1440; // 3 小節目の頭（2 小節目は 3/4）
        project.TempoChanges.Add(new TempoChange(third, 100)); // 3 小節目から 100 に戻す
        project.MeterChanges.Add(new MeterChange(1, 3, 4));    // 2 小節目だけ 3/4
        project.MeterChanges.Add(new MeterChange(2, 4, 4));
        project.Tracks[0].Notes.Add(new NoteEvent(Bar, 480, 60, 100)); // 2 小節目の頭（ティック 1920）
        project.Tracks[0].Notes.Add(new NoteEvent(third, 480, 67, 100));
        project.Loop = new LoopRange { StartTick = Bar, EndTick = third };

        BarEditing.Repeat(project, new BarSection(1, 2));

        Assert.Equal(new[] { (1, 3, 4), (3, 4, 4) }, project.MeterChanges.Select(m => (m.BarIndex, m.Numerator, m.Denominator)));
        Assert.Equal(new[] { (Bar, 150.0), (third + 1440, 100.0) }, project.TempoChanges.Select(t => (t.Tick, t.Bpm)));
        Assert.Equal(new[] { Bar, third }, project.Tracks[0].Notes.Where(n => n.Note == 60).Select(n => n.StartTick).Order());
        Assert.Equal(third + 1440, project.Tracks[0].Notes.Single(n => n.Note == 67).StartTick);
        Assert.Equal((Bar, third), (project.Loop.StartTick, project.Loop.EndTick)); // 区間はそのまま（もう一度くり返せる）
    }

    [Fact]
    public void U_Q_BE_23_曲の頭に貼り付けると最初の拍子とテンポが変わり後ろは元に戻る()
    {
        SequencerProject source = NewProject();
        source.MeterChanges.Add(new MeterChange(1, 6, 8));
        source.TempoChanges.Add(new TempoChange(Bar, 90));
        BarBlock block = BarEditing.Copy(source, new BarSection(1, 2)); // 6/8・90 の 1 小節（1440）

        SequencerProject project = NewProject();
        project.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        BarEditing.Insert(project, -3, block); // 負は 0

        Assert.Equal((6, 8, 90.0), (project.Numerator, project.Denominator, project.Tempo));
        Assert.Equal(new[] { (1, 4, 4) }, project.MeterChanges.Select(m => (m.BarIndex, m.Numerator, m.Denominator)));
        Assert.Equal(new[] { (1440L, 120.0) }, project.TempoChanges.Select(t => (t.Tick, t.Bpm)));
        Assert.Equal(1440, project.Tracks[0].Notes[0].StartTick);
    }

    [Fact]
    public void U_Q_BE_24_貼り付けはトラックの種類が合うものだけ_レーンはあるものだけ()
    {
        SequencerProject source = NewProject();
        source.Tracks.Add(new SequencerTrack { Name = "3 本目" });
        source.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        source.Tracks[0].Automation.Add(new AutomationLane("track.volume") { Points = { new(0, 0.5) } });
        source.Tracks[0].Automation.Add(new AutomationLane("track.pan") { Points = { new(0, 0.1) } });
        source.Tracks[1].Clips.Add(Clip(0, 1));
        source.Tracks[2].Notes.Add(new NoteEvent(0, 480, 72, 100));
        BarBlock block = BarEditing.Copy(source, new BarSection(0, 1));

        // 貼り付け先：1 本目が音声・2 本目が MIDI（種類が逆）、3 本目はない
        var project = new SequencerProject();
        project.Tracks.Add(new SequencerTrack { Kind = TrackKind.Audio });
        project.Tracks.Add(new SequencerTrack());
        var volume = new AutomationLane("track.volume");
        project.Tracks[0].Automation.Add(volume);
        BarEditing.Insert(project, 2, block);

        Assert.Empty(project.Tracks[0].Notes);   // 音声トラックにノートは入れない
        Assert.Empty(project.Tracks[0].Clips);   // 写しの 1 本目にクリップはない
        Assert.Empty(project.Tracks[1].Clips);   // MIDI トラックにクリップは入れない
        Assert.Empty(project.Tracks[1].Notes);
        Assert.Equal(new AutomationPoint[] { new(2 * Bar, 0.5), new(3 * Bar, 0.5) }, volume.Points); // 空のレーンには写しの点だけ
        Assert.Single(project.Tracks[0].Automation); // ないレーンは作らない
    }

    [Fact]
    public void U_Q_BE_25_何度貼り付けても写しは変わらない()
    {
        SequencerProject project = NewProject();
        project.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        project.Tracks[1].Clips.Add(Clip(0, 1));
        project.Markers.Add(new SongMarker(0, "A"));
        BarBlock block = BarEditing.Copy(project, new BarSection(0, 1));
        BarEditing.Insert(project, 1, block);
        BarEditing.Insert(project, 2, block);
        Assert.Equal(new[] { 0L, Bar, 2 * Bar }, project.Tracks[0].Notes.Select(n => n.StartTick));
        Assert.Equal(new[] { 0L, Bar, 2 * Bar }, project.Tracks[1].Clips.Select(c => c.StartTick));
        Assert.Equal(new[] { 0L, Bar, 2 * Bar }, project.Markers.Select(m => m.Tick));
        Assert.Equal(0, block.Tracks[0].Notes[0].StartTick);
        Assert.Equal(0, block.Tracks[1].Clips[0].StartTick);
        Assert.Equal(0, block.Markers[0].Tick);
    }

    [Fact]
    public void U_Q_BE_26_区間の中の拍子とテンポの変化もくり返す()
    {
        SequencerProject project = NewProject();
        project.MeterChanges.Add(new MeterChange(2, 3, 4));       // 3 小節目から 3/4
        project.TempoChanges.Add(new TempoChange(Bar + 960, 90)); // 2 小節目の途中から 90

        BarEditing.Repeat(project, new BarSection(1, 3));         // 2～3 小節目（1920～5280）を 5280 へ

        Assert.Equal(new[] { (2, 3, 4), (3, 4, 4), (4, 3, 4) }, project.MeterChanges.Select(m => (m.BarIndex, m.Numerator, m.Denominator)));
        Assert.Equal(new[] { (2880L, 90.0), (5280L, 120.0), (6240L, 90.0) }, project.TempoChanges.Select(t => (t.Tick, t.Bpm)));
    }

    // ───────── 消して詰める ─────────

    [Fact]
    public void U_Q_BE_30_区間を消して詰める()
    {
        SequencerProject project = NewProject();
        SequencerTrack midi = project.Tracks[0];
        var keep = new NoteEvent(0, 480, 60, 100);
        var inside = new NoteEvent(Bar + 10, 100, 61, 100);
        var spanning = new NoteEvent(Bar - 100, Bar + 200, 62, 100);
        var after = new NoteEvent(2 * Bar + 5, 10, 63, 100);
        midi.Notes.AddRange(new[] { keep, inside, spanning, after });
        project.ChordTrack.Add(new ChordRegion(0, Bar + 100, "C"));
        project.ChordTrack.Add(new ChordRegion(Bar + 100, 100, "D"));   // 区間の中
        project.ChordTrack.Add(new ChordRegion(Bar + 200, Bar, "E"));   // 終わりをまたぐ
        project.Markers.Add(new SongMarker(0, "頭"));
        project.Markers.Add(new SongMarker(Bar, "消える"));
        project.Markers.Add(new SongMarker(2 * Bar, "B"));
        project.Loop = new LoopRange { StartTick = 0, EndTick = 3 * Bar, Enabled = true };

        BarEditing.Delete(project, new BarSection(1, 2));

        Assert.Equal(new[] { keep, spanning, after }, midi.Notes);
        Assert.Equal((Bar - 100, 200L), (spanning.StartTick, spanning.LengthTicks));
        Assert.Equal(Bar + 5, after.StartTick);
        Assert.Equal(new[] { (0L, Bar, "C"), (Bar, 200L, "E") }, project.ChordTrack.Select(c => (c.StartTick, c.LengthTicks, c.Name)));
        Assert.Equal(new[] { (0L, "頭"), (Bar, "B") }, project.Markers.Select(m => (m.Tick, m.Name)));
        Assert.Equal((0L, 2 * Bar), (project.Loop.StartTick, project.Loop.EndTick));
    }

    [Fact]
    public void U_Q_BE_31_ループ範囲が区間の中だけなら詰めた後の同じ位置にする()
    {
        SequencerProject project = NewProject();
        project.Loop = new LoopRange { StartTick = Bar, EndTick = 2 * Bar, Enabled = true };
        BarEditing.Delete(project, new BarSection(1, 2));
        Assert.Equal((Bar, 2 * Bar, true), (project.Loop.StartTick, project.Loop.EndTick, project.Loop.Enabled));
    }

    [Fact]
    public void U_Q_BE_32_区間にかかるクリップを切り取る()
    {
        SequencerProject project = NewProject();
        SequencerTrack audio = project.Tracks[1];
        AudioClipRegion before = Clip(0, 1);              // 区間の前で終わる
        AudioClipRegion head = Clip(Bar / 2, 2);          // 1～3 秒：頭をまたぐ
        AudioClipRegion inside = Clip(Bar + 100, 0.5);    // 区間の中
        AudioClipRegion tail = Clip(Bar + (Bar / 2), 2);  // 3～5 秒：終わりをまたぐ
        AudioClipRegion spanning = Clip(Bar / 2, 5);      // 1～6 秒：区間をまたぐ
        AudioClipRegion endsAtB = Clip(Bar + (Bar / 2), 1); // 3～4 秒：区間の終わりちょうどで終わる
        AudioClipRegion after = Clip(3 * Bar, 1);
        audio.Clips.AddRange(new[] { before, head, inside, tail, spanning, endsAtB, after });

        BarEditing.Delete(project, new BarSection(1, 2)); // 2～4 秒を消す

        Assert.Equal(new[] { before, head, tail, spanning }, audio.Clips.Take(4));
        Assert.Equal(6, audio.Clips.Count);
        Assert.Equal(new AudioClipState(0, 0, 1, 0.25, 0.25, -3), before.State);
        Assert.Equal(new AudioClipState(Bar / 2, 0, 1, 0.25, 0, -3), head.State);
        Assert.Equal(new AudioClipState(Bar, 1, 1, 0, 0.25, -3), tail.State);
        Assert.Equal(new AudioClipState(Bar / 2, 0, 1, 0.25, 0, -3), spanning.State);
        AudioClipRegion rest = audio.Clips[4];
        Assert.Equal(new AudioClipState(Bar, 3, 2, 0, 0.25, -3), rest.State);
        Assert.Same(after, audio.Clips[5]);
        Assert.Equal(2 * Bar, after.StartTick);
    }

    [Fact]
    public void U_Q_BE_33_消すと区間の後ろの拍子とテンポを区間の頭から使う()
    {
        SequencerProject project = NewProject();
        project.MeterChanges.Add(new MeterChange(2, 3, 4)); // 区間の中（消える）
        project.MeterChanges.Add(new MeterChange(3, 5, 4)); // 区間の終わりの小節
        project.MeterChanges.Add(new MeterChange(5, 4, 4)); // 区間の後ろ（詰める）
        long bar3 = 2 * Bar + 1440;                          // 4 小節目の頭
        project.TempoChanges.Add(new TempoChange(2 * Bar, 90));  // 区間の中
        project.TempoChanges.Add(new TempoChange(bar3 + 4800, 140)); // 区間の後ろ

        BarEditing.Delete(project, new BarSection(1, 3)); // 2～3 小節目（1920＋1440）

        Assert.Equal(new[] { (1, 5, 4), (3, 4, 4) }, project.MeterChanges.Select(m => (m.BarIndex, m.Numerator, m.Denominator)));
        Assert.Equal(new[] { (Bar, 90.0), (Bar + 4800, 140.0) }, project.TempoChanges.Select(t => (t.Tick, t.Bpm)));
    }

    [Fact]
    public void U_Q_BE_34_曲の頭から消す()
    {
        SequencerProject project = NewProject();
        project.MeterChanges.Add(new MeterChange(1, 3, 4));
        project.TempoChanges.Add(new TempoChange(Bar, 80));
        project.Tracks[0].Notes.Add(new NoteEvent(Bar, 10, 60, 100));
        BarEditing.Delete(project, new BarSection(0, 1));
        Assert.Equal((3, 4, 80.0), (project.Numerator, project.Denominator, project.Tempo));
        Assert.Empty(project.MeterChanges);
        Assert.Empty(project.TempoChanges);
        Assert.Equal(0, project.Tracks[0].Notes[0].StartTick);
    }

    [Fact]
    public void U_Q_BE_35_消してもオートメーションの前後の形は変えない()
    {
        SequencerProject project = NewProject();
        var lane = new AutomationLane("track.volume") { Points = { new(0, 0), new(Bar + 960, 1), new(4 * Bar, 0) } };
        var single = new AutomationLane("track.pan") { Points = { new(Bar + 10, 0.3) } }; // 区間の中の 1 点だけ
        var empty = new AutomationLane("track.reverb");
        project.Tracks[0].Automation.AddRange(new[] { lane, single, empty });

        BarEditing.Delete(project, new BarSection(1, 2));

        // 区間の頭で 2/3 → 区間の終わりの値（1 → 0 の 1/5 の所 = 0.8）へ段差、以降は詰める
        Assert.Equal(4, lane.Points.Count);
        Assert.Equal(new AutomationPoint(0, 0), lane.Points[0]);
        Assert.Equal(Bar, lane.Points[1].Tick);
        Assert.Equal(1920.0 / 2880, lane.Points[1].Value, 9);
        Assert.Equal(Bar, lane.Points[2].Tick);
        Assert.Equal(0.8, lane.Points[2].Value, 9);
        Assert.Equal(new AutomationPoint(3 * Bar, 0), lane.Points[3]);
        Assert.Equal(new AutomationPoint[] { new(Bar, 0.3) }, single.Points); // 同じ位置・同じ値は 1 つにまとめる
        Assert.Empty(empty.Points);
    }

    // ───────── 元に戻す控え ─────────

    [Fact]
    public void U_Q_BE_40_控えに戻すと同じものに元の値が戻る()
    {
        SequencerProject project = NewProject();
        project.Tempo = 110;
        project.TempoChanges.Add(new TempoChange(Bar, 90));
        project.MeterChanges.Add(new MeterChange(1, 3, 4));
        var note = new NoteEvent(Bar + 10, 100, 60, 100);
        project.Tracks[0].Notes.Add(note);
        var lane = new AutomationLane("track.volume") { Points = { new(0, 0.2), new(Bar * 2, 0.8) } };
        project.Tracks[0].Automation.Add(lane);
        AudioClipRegion clip = Clip(Bar / 2, 3);
        project.Tracks[1].Clips.Add(clip);
        project.ChordTrack.Add(new ChordRegion(0, Bar * 2, "C"));
        var marker = new SongMarker(Bar, "A");
        project.Markers.Add(marker);
        project.Loop = new LoopRange { StartTick = Bar, EndTick = 2 * Bar, Enabled = true };
        string original = ProjectSerializer.Serialize(project);

        TimelineSnapshot snapshot = TimelineSnapshot.Capture(project);
        BarEditing.Delete(project, new BarSection(0, 2));
        marker.Name = "変えた";
        Assert.NotEqual(original, ProjectSerializer.Serialize(project));

        snapshot.Restore(project);

        Assert.Equal(original, ProjectSerializer.Serialize(project));
        Assert.Same(note, project.Tracks[0].Notes[0]);
        Assert.Same(clip, Assert.Single(project.Tracks[1].Clips));
        Assert.Same(marker, project.Markers[0]);
        Assert.Same(lane, project.Tracks[0].Automation[0]);
    }

    [Fact]
    public void U_Q_BE_41_控えの引数の検査()
    {
        Assert.Throws<ArgumentNullException>(() => TimelineSnapshot.Capture(null!));
        Assert.Throws<ArgumentNullException>(() => TimelineSnapshot.Capture(NewProject()).Restore(null!));
        Assert.Throws<ArgumentNullException>(() => BarEditing.SectionFromLoop(null!));
        Assert.Throws<ArgumentNullException>(() => BarEditing.SectionBetweenMarkers(null!, 0));
        Assert.Throws<ArgumentNullException>(() => BarEditing.Copy(null!, new BarSection(0, 1)));
        Assert.Throws<ArgumentNullException>(() => BarEditing.Copy(NewProject(), null!));
        Assert.Throws<ArgumentNullException>(() => BarEditing.Insert(null!, 0, new BarBlock()));
        Assert.Throws<ArgumentNullException>(() => BarEditing.Insert(NewProject(), 0, null!));
        Assert.Throws<ArgumentNullException>(() => BarEditing.Delete(null!, new BarSection(0, 1)));
        Assert.Throws<ArgumentNullException>(() => BarEditing.Delete(NewProject(), null!));
    }

    // ───────── マーカーの保存 ─────────

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData(" サビ ", "サビ")]
    [InlineData("1234567890123456789012345678901234567890", "1234567890123456789012345678901234567890")]  // 40 文字はそのまま
    [InlineData("12345678901234567890123456789012345678901", "1234567890123456789012345678901234567890")] // 41 文字は切る
    public void U_Q_BE_50_マーカー名を直す(string? name, string? expected) =>
        Assert.Equal(expected, SongMarker.CleanName(name));

    [Fact]
    public void U_Q_BE_51_マーカーの保存と読み込み()
    {
        SequencerProject project = NewProject();
        project.Markers.Add(new SongMarker(Bar * 2, "サビ"));
        project.Markers.Add(new SongMarker(0, " イントロ "));
        project.Markers.Add(new SongMarker(-1, "負"));
        project.Markers.Add(new SongMarker(100, " "));
        project.Markers.Add(new SongMarker(Bar * 2, "サビ2")); // 同じ位置は後のもの
        project.Markers.Add(null!);

        SequencerProject loaded = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(project));

        Assert.Equal(new[] { (0L, "イントロ"), (Bar * 2, "サビ2") }, loaded.Markers.Select(m => (m.Tick, m.Name)));
        Assert.Equal(SequencerProject.VersionWithoutTimeChanges, loaded.Version); // マーカーだけなら版 2 のまま
        var marker = new SongMarker(5, "x");
        SongMarker copy = marker.Clone();
        Assert.NotSame(marker, copy);
        Assert.Equal((5L, "x"), (copy.Tick, copy.Name));
    }

    [Fact]
    public void U_Q_BE_52_マーカーのない旧ファイルは空()
    {
        SequencerProject loaded = ProjectSerializer.Deserialize("{\"version\":2,\"ticksPerQuarter\":480,\"tracks\":[{}],\"markers\":null}");
        Assert.Empty(loaded.Markers);
        loaded = ProjectSerializer.Deserialize("{\"version\":2,\"ticksPerQuarter\":480,\"tracks\":[{}]}");
        Assert.Empty(loaded.Markers);
    }
}
