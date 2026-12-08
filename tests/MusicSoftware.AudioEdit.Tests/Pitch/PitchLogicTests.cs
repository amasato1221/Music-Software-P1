using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pitch;

namespace MusicSoftware.AudioEdit.Tests.Pitch;

/// <summary>音程ページの計算部分（PitchTrack / PitchAnalyzer / NoteSegmenter / PitchNoteEdit / PitchShiftCurve / PitchRenderer / PitchRollLayout）のテスト。</summary>
public sealed class PitchLogicTests
{
    private const int Rate = AudioClip.SampleRate;

    /// <summary>音程の線を描く関数から正弦波を作る（位相を積み重ねるので音程が変わっても途切れない）。</summary>
    internal static float[] Tone(double seconds, Func<double, double> noteAt, float amp = 0.5f)
    {
        int n = (int)(Rate * seconds);
        var s = new float[n];
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double note = noteAt(t);
            if (double.IsNaN(note))
            {
                continue;
            }

            phase += 2 * Math.PI * 440 * Math.Pow(2, (note - 69) / 12) / Rate;
            s[i] = (float)(amp * Math.Sin(phase));
        }

        return s;
    }

    private static PitchTrack Track(params float[] notes) => new(notes, Rate);

    private static float[] Repeat(float value, int count) => Enumerable.Repeat(value, count).ToArray();

    // ── PitchTrack ──

    [Fact]
    public void 線_引数と範囲外()
    {
        Assert.Throws<ArgumentNullException>(() => new PitchTrack(null!, Rate));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchTrack(new float[1], 0));
        PitchTrack t = Track(69f, float.NaN);
        Assert.Equal(2, t.FrameCount);
        Assert.Equal(0.01, t.FrameSeconds, 9);
        Assert.Equal(69f, t[0]);
        Assert.True(float.IsNaN(t[-1]));     // 範囲外（前）
        Assert.True(float.IsNaN(t[2]));      // 範囲外（後）
        Assert.True(t.IsVoiced(0));
        Assert.False(t.IsVoiced(1));
    }

    // ── PitchAnalyzer ──

    [Theory]
    [InlineData(57.0)]   // A3 220Hz
    [InlineData(69.0)]   // A4 440Hz
    [InlineData(69.35)]  // ずれた音
    [InlineData(81.0)]   // A5 880Hz
    public void 解析_正弦波の音程が分かる(double note)
    {
        PitchTrack track = PitchAnalyzer.Analyze(Tone(0.5, _ => note), Rate);
        Assert.Equal(50, track.FrameCount);
        for (int f = 5; f < 45; f++)
        {
            Assert.InRange(track[f], note - 0.05, note + 0.05);
        }
    }

    [Fact]
    public void 解析_無音は音程なし_端数の長さも区切りに入る()
    {
        PitchTrack track = PitchAnalyzer.Analyze(new float[1000], Rate);
        Assert.Equal(3, track.FrameCount);   // 480 + 480 + 40
        Assert.All(Enumerable.Range(0, 3), f => Assert.False(track.IsVoiced(f)));
    }

    [Fact]
    public void 解析_雑音は音程なし()
    {
        var random = new Random(1);
        var window = new float[PitchAnalyzer.WindowSize];
        for (int i = 0; i < window.Length; i++)
        {
            window[i] = (float)(random.NextDouble() - 0.5);
        }

        Assert.Null(PitchAnalyzer.DetectFrequency(window, Rate));   // 相関が弱い
    }

    [Fact]
    public void 解析_範囲より低い音は山がなく音程なし()
    {
        float[] low = Tone(PitchAnalyzer.WindowSize / (double)Rate + 0.001, _ => 69 - 12 * Math.Log2(440 / 30.0));   // 30Hz
        Assert.Null(PitchAnalyzer.DetectFrequency(low.AsSpan(0, PitchAnalyzer.WindowSize), Rate));
    }

    [Fact]
    public void 解析_引数の誤り()
    {
        Assert.Throws<ArgumentNullException>(() => PitchAnalyzer.Analyze(null!, Rate));
        Assert.Throws<ArgumentOutOfRangeException>(() => PitchAnalyzer.Analyze(new float[1], 0));
        Assert.Throws<ArgumentException>(() => PitchAnalyzer.DetectFrequency(new float[10], Rate));
    }

    // ── NoteSegmenter ──

    [Fact]
    public void 区切り_空と引数()
    {
        Assert.Throws<ArgumentNullException>(() => NoteSegmenter.Segment(null!));
        Assert.Empty(NoteSegmenter.Segment(Track()));
        Assert.Empty(NoteSegmenter.Segment(Track(Repeat(float.NaN, 10))));
    }

    [Fact]
    public void 区切り_安定した1音()
    {
        var s = NoteSegmenter.Segment(Track(Repeat(69f, 20))).Single();
        Assert.Equal((0, 20, 69.0, 20), (s.StartFrame, s.EndFrame, s.Center, s.Length));
    }

    [Fact]
    public void 区切り_短い途切れは続け_長い途切れで分ける()
    {
        float[] shortGap = Repeat(69f, 10).Concat(Repeat(float.NaN, 2)).Concat(Repeat(69f, 10)).ToArray();
        Assert.Single(NoteSegmenter.Segment(Track(shortGap)));

        float[] longGap = Repeat(69f, 10).Concat(Repeat(float.NaN, 3)).Concat(Repeat(71f, 10)).ToArray();
        var notes = NoteSegmenter.Segment(Track(longGap));
        Assert.Equal(2, notes.Count);
        Assert.Equal((0, 10), (notes[0].StartFrame, notes[0].EndFrame));
        Assert.Equal((13, 23, 71.0), (notes[1].StartFrame, notes[1].EndFrame, notes[1].Center));
    }

    [Fact]
    public void 区切り_短すぎる音は捨てる()
    {
        float[] values = Repeat(69f, 4).Concat(Repeat(float.NaN, 5)).Concat(Repeat(72f, 5)).ToArray();
        var s = NoteSegmenter.Segment(Track(values)).Single();
        Assert.Equal(72.0, s.Center);
    }

    [Fact]
    public void 区切り_音程が飛んで続いたら別の音()
    {
        float[] values = Repeat(69f, 10).Concat(Repeat(72f, 10)).ToArray();
        var notes = NoteSegmenter.Segment(Track(values));
        Assert.Equal(2, notes.Count);
        Assert.Equal((0, 10, 69.0), (notes[0].StartFrame, notes[0].EndFrame, notes[0].Center));
        Assert.Equal((10, 20, 72.0), (notes[1].StartFrame, notes[1].EndFrame, notes[1].Center));
    }

    [Fact]
    public void 区切り_一瞬の飛びとビブラートは1音のまま()
    {
        // 2 区切りだけ離れて戻る
        float[] blip = Repeat(69f, 10).Concat(Repeat(72f, 2)).Concat(Repeat(69f, 10)).ToArray();
        Assert.Single(NoteSegmenter.Segment(Track(blip)));

        // ±0.5 半音・5Hz のビブラート
        float[] vibrato = Enumerable.Range(0, 100).Select(f => (float)(69 + 0.5 * Math.Sin(2 * Math.PI * 5 * f * 0.01))).ToArray();
        var s = NoteSegmenter.Segment(Track(vibrato)).Single();
        Assert.InRange(s.Center, 68.9, 69.1);
    }

    [Fact]
    public void 区切り_偶数個の中央値は真ん中2つの平均()
    {
        var s = NoteSegmenter.Segment(Track(69f, 69f, 69.2f, 69.2f, 69.4f, 69.4f)).Single();
        Assert.Equal(69.2, s.Center, 5);
    }

    // ── PitchNoteEdit ──

    private static readonly PitchSegment Seg = new(0, 10, 69.3);

    [Fact]
    public void 編集_目標と中心()
    {
        var e = new PitchNoteEdit(Seg, Shift: 2, Correction: 0.5, Vibrato: 1);
        Assert.Equal(69, e.NearestNote);
        Assert.Equal(71, e.TargetNote);
        Assert.Equal(69.3 - 0.15 + 2, e.EditedCenter, 9);
        Assert.Equal(70, new PitchNoteEdit(new PitchSegment(0, 1, 69.5)).NearestNote);   // ちょうど真ん中は上
    }

    [Theory]
    [InlineData(0, 0.0, 1.0, false)]   // どれも元のまま
    [InlineData(1, 0.0, 1.0, true)]    // 上下だけ
    [InlineData(0, 0.3, 1.0, true)]    // 寄せるだけ
    [InlineData(0, 0.0, 0.5, true)]    // ビブラートだけ
    public void 編集_編集ありの判定(int shift, double correction, double vibrato, bool expected)
    {
        Assert.Equal(expected, new PitchNoteEdit(Seg, shift, correction, vibrato).HasEdits);
    }

    [Fact]
    public void 編集_範囲外は収める_NaNは初期値()
    {
        var c = new PitchNoteEdit(Seg, 99, 5, 9).Clamped();
        Assert.Equal((24, 1.0, 2.0), (c.Shift, c.Correction, c.Vibrato));
        c = new PitchNoteEdit(Seg, -99, -1, -1).Clamped();
        Assert.Equal((-24, 0.0, 0.0), (c.Shift, c.Correction, c.Vibrato));
        c = new PitchNoteEdit(Seg, 0, double.NaN, double.NaN).Clamped();
        Assert.Equal((0, 0.0, 1.0), (c.Shift, c.Correction, c.Vibrato));
    }

    [Fact]
    public void 編集_区切りごとの変化()
    {
        var e = new PitchNoteEdit(Seg, Shift: 1, Correction: 1, Vibrato: 0);
        // 中心の変化 = -0.3 + 1 = 0.7。揺れ 69.8-69.3=0.5 を 0 倍 → -0.5
        Assert.Equal(0.7, e.ShiftAt(float.NaN), 6);
        Assert.Equal(0.2, e.ShiftAt(69.8f), 5);
        Assert.Equal(70.0, e.EditedNoteAt(69.8f), 5);
        Assert.True(double.IsNaN(e.EditedNoteAt(float.NaN)));
        var doubled = new PitchNoteEdit(Seg, Vibrato: 2);
        Assert.Equal(0.5, doubled.ShiftAt(69.8f), 5);
    }

    // ── PitchShiftCurve ──

    [Fact]
    public void 変化の線_引数と編集なし()
    {
        Assert.Throws<ArgumentNullException>(() => PitchShiftCurve.Build(null!, Array.Empty<PitchNoteEdit>()));
        Assert.Throws<ArgumentNullException>(() => PitchShiftCurve.Build(Track(69f), null!));
        float[] curve = PitchShiftCurve.Build(Track(Repeat(69f, 10)), new[] { new PitchNoteEdit(new PitchSegment(0, 10, 69)) });
        Assert.All(curve, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 変化の線_区間の中は一定_境目はなめらか_範囲外の区間は切る()
    {
        PitchTrack track = Track(Repeat(69f, 20));
        var edits = new[] { new PitchNoteEdit(new PitchSegment(5, 30, 69), Shift: 3) };
        float[] curve = PitchShiftCurve.Build(track, edits);
        Assert.Equal(20, curve.Length);
        Assert.Equal(0f, curve[3]);
        Assert.Equal(1f, curve[4], 5);       // (0+0+3)/3
        Assert.Equal(2f, curve[5], 5);       // (0+3+3)/3
        Assert.Equal(3f, curve[10], 5);
        Assert.Equal(3f, curve[19], 5);      // 端は範囲内だけで平均
    }

    // ── PitchRenderer ──

    [Fact]
    public void 変換_引数と変化なしは元のまま()
    {
        AudioClip clip = AudioClip.FromInterleaved(Tone(0.1, _ => 69), 1, Rate);
        PitchTrack track = Track(Repeat(69f, 10));
        Assert.Throws<ArgumentNullException>(() => PitchRenderer.Render(null!, track, Array.Empty<float>()));
        Assert.Throws<ArgumentNullException>(() => PitchRenderer.Render(clip, null!, Array.Empty<float>()));
        Assert.Throws<ArgumentNullException>(() => PitchRenderer.Render(clip, track, null!));
        Assert.Throws<ArgumentNullException>(() => PitchRenderer.BuildWeight(10, null!));
        Assert.Throws<ArgumentNullException>(() => PitchRenderer.PlanGrains(10, null!, Array.Empty<float>()));
        Assert.Throws<ArgumentNullException>(() => PitchRenderer.PlanGrains(10, track, null!));
        Assert.Same(clip, PitchRenderer.Render(clip, track, new float[10]));
        Assert.Same(clip, PitchRenderer.Render(clip, track, Array.Empty<float>()));
    }

    [Fact]
    public void 変換_一部だけ音程を上げ_ほかは元のまま_長さは同じ()
    {
        // 2 秒の A4。0.8～1.2 秒だけ +2 半音
        AudioClip clip = AudioClip.FromInterleaved(Tone(2.0, _ => 69), 1, Rate);
        var curve = new float[200];
        for (int h = 80; h < 120; h++)
        {
            curve[h] = 2;
        }

        AudioClip result = PitchRenderer.Render(clip, PitchAnalyzer.Analyze(clip.ToMono(), Rate), curve);
        Assert.Equal(clip.FrameCount, result.FrameCount);

        PitchTrack track = PitchAnalyzer.Analyze(result.ToMono(), Rate);
        Assert.InRange(track[100], 70.9, 71.1);   // 変えた所は B4
        Assert.InRange(track[20], 68.95, 69.05);  // 変えない所は A4

        // 変化から十分離れた所はサンプルまで同じ
        for (int f = 0; f < Rate / 4; f++)
        {
            Assert.Equal(clip.Get(f, 0), result.Get(f, 0));
            Assert.Equal(clip.Get(f, 1), result.Get(f, 1));
        }

        // 音量は元と同じくらい
        float peak = 0;
        for (int f = Rate * 95 / 100; f < Rate * 105 / 100; f++)
        {
            peak = Math.Max(peak, Math.Abs(result.Get(f, 0)));
        }

        Assert.InRange(peak, 0.4f, 0.6f);
    }

    [Fact]
    public void 変換_使う割合はなだらかに0へ戻る()
    {
        int hop = PitchAnalyzer.HopSize;
        int frames = hop * 40;
        var curve = new float[20];   // 線が音より短くても良い（足りない所は 0）
        curve[0] = 1;
        float[] w = PitchRenderer.BuildWeight(frames, curve);
        int reach = PitchRenderer.Reach;
        Assert.Equal(1f, w[0]);
        Assert.Equal(1f, w[(reach + 1) * hop - 1]);
        Assert.Equal(1f, w[(reach + 1) * hop], 5);           // 次の区切りの頭は 1
        Assert.Equal(0.5f, w[(reach + 1) * hop + hop / 2], 5);   // 真ん中は 0.5
        Assert.Equal(0f, w[(reach + 2) * hop]);              // その先は 0

        // 後ろ側：変化のある区切りの手前で 0 から 1 へ上がる
        var late = new float[40];
        late[37] = -1;   // 最後の区切り（39）まで届く
        w = PitchRenderer.BuildWeight(frames, late);
        int startHop = 37 - reach;
        Assert.Equal(0f, w[(startHop - 2) * hop]);
        Assert.Equal(0.5f, w[(startHop - 1) * hop + hop / 2], 5);
        Assert.Equal(1f, w[startHop * hop]);
        Assert.Equal(1f, w[frames - 1]);
    }

    [Fact]
    public void 変換_切り出しの計画は新しい周期の間隔_音程のない所と線の外は元の間隔()
    {
        // 10 区切り：前半 5 つは A4（周期 109.09 サンプル）、後半 5 つは音程なし
        PitchTrack track = Track(Repeat(69f, 5).Concat(Repeat(float.NaN, 5)).ToArray());
        var curve = new float[] { 12, 12 };   // 最初の 2 区切りだけ 1 オクターブ上（線は 10 区切りより短い）
        var grains = PitchRenderer.PlanGrains(track.FrameCount * PitchAnalyzer.HopSize, track, curve).ToList();

        Assert.Equal(new PitchRenderer.Grain(0, 0, 110), grains[0]);
        Assert.Equal(54, grains[1].Target);                 // 周期の半分の間隔
        Assert.Equal(0, grains[1].Source);                  // 近い元の印はまだ 0
        var middle = grains.First(g => g.Target >= 3 * PitchAnalyzer.HopSize);   // 線の外 → 元の周期
        var next = grains[grains.IndexOf(middle) + 1];
        Assert.InRange(next.Target - middle.Target, 108, 110);
        var unvoiced = grains.Where(g => g.Source >= 6 * PitchAnalyzer.HopSize).ToList();
        Assert.All(unvoiced, g => Assert.Equal(PitchRenderer.UnvoicedPeriod, g.Half));
    }

    // ── PitchRollLayout ──

    [Fact]
    public void 座標_時刻と音程の変換()
    {
        var l = new PitchRollLayout(1000, 250, 10, 60, 84);
        Assert.Equal(25, l.Rows);
        Assert.Equal(10, l.RowHeight);
        Assert.Equal(500, l.X(5));
        Assert.Equal(5, l.SecondsAt(500));
        Assert.Equal(0, l.SecondsAt(-10));      // 範囲外は端
        Assert.Equal(10, l.SecondsAt(2000));
        Assert.Equal(5, l.Y(84));                // 一番上の行の中心
        Assert.Equal(245, l.Y(60));
        Assert.Equal(2, l.SemitonesForDrag(-20));     // 上へ 2 行
        Assert.Equal(-1, l.SemitonesForDrag(14));     // 下へ 1.4 行 → -1
        Assert.Equal(-2, l.SemitonesForDrag(15));     // 下へ 1.5 行 → 四捨五入で -2
    }

    [Fact]
    public void 座標_長さや幅が0のとき()
    {
        var l = new PitchRollLayout(0, 0, 0, 60, 59);
        Assert.Equal(1, l.Rows);
        Assert.Equal(0, l.X(1));
        Assert.Equal(0, l.SecondsAt(1));
        Assert.Equal(0, l.SemitonesForDrag(30));
    }
}
