using MusicSoftware.Recorder.Comping;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Tests;

/// <summary>テイク録音のロジック：ループ設定、テイク分割、区間選択、完成版の作成、波形、位置の計算。</summary>
public class TakeCompLogicTests
{
    // ── LoopSettings ──

    [Fact]
    public void ループ設定_既定値と長さの計算()
    {
        var s = new LoopSettings();
        Assert.Equal(120, s.Bpm);
        Assert.Equal(4, s.BeatsPerBar);
        Assert.Equal(4, s.Bars);
        Assert.Equal(1, s.CountInBars);
        Assert.True(s.ClickEnabled);
        Assert.True(s.SnapToBeat);
        Assert.Equal(0, s.LatencyMs);
        Assert.Null(s.BackingFile);
        Assert.Equal(0.5, s.BeatSeconds);
        Assert.Equal(8.0, s.LoopSeconds);
        Assert.Equal(24000, s.BeatFrames(48000));
        Assert.Equal(384000, s.LoopFrames(48000));
        Assert.Equal(96000, s.CountInFrames(48000));
        s.LatencyMs = 10;
        Assert.Equal(480, s.LatencyFrames(48000));
        Assert.True(s.IsLoopLengthAllowed);
    }

    [Fact]
    public void ループ設定_自動補正は既定でオン_写しにも引き継ぐ()
    {
        Assert.True(new LoopSettings().AutoLatency);
        Assert.True(new LoopSettings().Normalized().AutoLatency);
        Assert.False(new LoopSettings { AutoLatency = false }.Normalized().AutoLatency);
    }

    /// <summary>
    /// 判定「自動補正がオン && 自動の値が正」の複数条件網羅（4通り）。手動の 10ms は常に足す。
    /// </summary>
    [Theory]
    [InlineData(true, 30.0, 40.0)]     // 真・真 → 自動の分を足す
    [InlineData(true, 0.0, 10.0)]      // 真・偽（0 ちょうど）→ 足さない
    [InlineData(true, -5.0, 10.0)]     // 真・偽（負）→ 足さない
    [InlineData(false, 30.0, 10.0)]    // 偽・真 → 足さない
    [InlineData(false, 0.0, 10.0)]     // 偽・偽 → 足さない
    public void ループ設定_遅れ補正の合計(bool auto, double autoMs, double expected)
    {
        var s = new LoopSettings { AutoLatency = auto, LatencyMs = 10 };
        Assert.Equal(expected, s.TotalLatencyMs(autoMs), 6);
    }

    [Fact]
    public void ループ設定_遅れ補正のフレーム数_自動の分を含める()
    {
        var s = new LoopSettings { LatencyMs = 10 };
        Assert.Equal(480, s.LatencyFrames(48000));           // 手動の分だけ
        Assert.Equal(480 + 1200, s.LatencyFrames(48000, 25)); // 自動 25ms を足す
        Assert.Equal(463, s.LatencyFrames(44100, 0.5));       // 10.5ms × 44.1 = 463.05 → 四捨五入で 463
    }

    [Fact]
    public void ループ設定_範囲外は範囲内に収める_下限()
    {
        var s = new LoopSettings { Bpm = 1, BeatsPerBar = 0, Bars = 0, CountInBars = -1, LatencyMs = -5, BackingFile = "  ", ClickEnabled = false, SnapToBeat = false }.Normalized();
        Assert.Equal(LoopSettings.MinBpm, s.Bpm);
        Assert.Equal(LoopSettings.MinBeatsPerBar, s.BeatsPerBar);
        Assert.Equal(LoopSettings.MinBars, s.Bars);
        Assert.Equal(0, s.CountInBars);
        Assert.Equal(0, s.LatencyMs);
        Assert.Null(s.BackingFile);
        Assert.False(s.ClickEnabled);
        Assert.False(s.SnapToBeat);
    }

    [Fact]
    public void ループ設定_範囲外は範囲内に収める_上限と伴奏()
    {
        var s = new LoopSettings { Bpm = 999, BeatsPerBar = 9, Bars = 99, CountInBars = 5, LatencyMs = 9999, BackingFile = "a.wav" }.Normalized();
        Assert.Equal(LoopSettings.MaxBpm, s.Bpm);
        Assert.Equal(LoopSettings.MaxBeatsPerBar, s.BeatsPerBar);
        Assert.Equal(LoopSettings.MaxBars, s.Bars);
        Assert.Equal(LoopSettings.MaxCountInBars, s.CountInBars);
        Assert.Equal(LoopSettings.MaxLatencyMs, s.LatencyMs);
        Assert.Equal("a.wav", s.BackingFile);
    }

    [Theory]
    [InlineData(60, 4, 8, true)]    // ちょうど 32 秒
    [InlineData(60, 4, 30, true)]   // ちょうど 120 秒（上限）
    [InlineData(40, 7, 16, false)]  // 168 秒
    public void ループ設定_長さの上限(int bpm, int beats, int bars, bool allowed)
    {
        var s = new LoopSettings { Bpm = bpm, BeatsPerBar = beats, Bars = bars };
        Assert.Equal(allowed, s.IsLoopLengthAllowed);
    }

    // ── TakeSplitter ──

    private sealed class RecordingSink : ITakeSink
    {
        public List<string> Events { get; } = new();

        public Dictionary<int, List<float>> Data { get; } = new();

        private int _current;

        public void BeginTake(int index)
        {
            _current = index;
            Data[index] = new List<float>();
            Events.Add($"begin {index}");
        }

        public void Write(ReadOnlySpan<float> samples) => Data[_current].AddRange(samples.ToArray());

        public void EndTake(int index, long frames, bool keep) => Events.Add($"end {index} {frames} {keep}");
    }

    private static float[] Ramp(int count, int start = 0) => Enumerable.Range(start, count).Select(i => (float)i).ToArray();

    [Fact]
    public void 分割_引数の検査()
    {
        var sink = new RecordingSink();
        Assert.Throws<ArgumentOutOfRangeException>(() => new TakeSplitter(0, 0, 1, 1, 0, sink));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TakeSplitter(1, -1, 1, 1, 0, sink));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TakeSplitter(1, 0, 0, 1, 0, sink));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TakeSplitter(1, 0, 1, 0, 0, sink));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TakeSplitter(1, 0, 1, 1, -1, sink));
        Assert.Throws<ArgumentNullException>(() => new TakeSplitter(1, 0, 1, 1, 0, null!));
    }

    [Fact]
    public void 分割_頭を捨てて1周ごとに分ける_バッファをまたぐ()
    {
        var sink = new RecordingSink();
        var splitter = new TakeSplitter(1, 3, 4, 10, 2, sink);
        Assert.Equal(0, splitter.CurrentTake);
        splitter.Feed(Ramp(2));            // 全部捨てる（残り1）
        Assert.Empty(sink.Events);
        splitter.Feed(Ramp(7, 2));         // 2 を捨てて 3..8 → テイク1 = 3,4,5,6 / テイク2 = 7,8
        Assert.Equal(new[] { "begin 1", "end 1 4 True", "begin 2" }, sink.Events);
        Assert.Equal(2, splitter.CurrentTake);
        Assert.Equal(2, splitter.CurrentTakeFrames);
        Assert.Equal(1, splitter.CompletedTakes);
        splitter.Finish();                 // 2 フレーム ≧ 最小 2 → 残す
        Assert.Equal("end 2 2 True", sink.Events[^1]);
        Assert.Equal(new float[] { 3, 4, 5, 6 }, sink.Data[1]);
        Assert.Equal(new float[] { 7, 8 }, sink.Data[2]);
        Assert.Equal(2, splitter.CompletedTakes);
        Assert.Equal(0, splitter.CurrentTake);
    }

    [Fact]
    public void 分割_1つのバッファに複数周_ステレオ_端数は捨てる()
    {
        var sink = new RecordingSink();
        var splitter = new TakeSplitter(2, 0, 2, 10, 0, sink);
        splitter.Feed(Ramp(9));            // 4 フレーム＋端数1
        Assert.Equal(new[] { "begin 1", "end 1 2 True", "begin 2", "end 2 2 True" }, sink.Events);
        Assert.Equal(new float[] { 0, 1, 2, 3 }, sink.Data[1]);
        Assert.Equal(new float[] { 4, 5, 6, 7 }, sink.Data[2]);
        splitter.Finish();                 // テイク中でないので何もしない
        Assert.Equal(4, sink.Events.Count);
    }

    [Fact]
    public void 分割_短い途中のテイクは捨てる()
    {
        var sink = new RecordingSink();
        var splitter = new TakeSplitter(1, 0, 10, 10, 5, sink);
        splitter.Feed(Ramp(4));
        splitter.Finish();
        Assert.Equal(new[] { "begin 1", "end 1 4 False" }, sink.Events);
        Assert.Equal(0, splitter.CompletedTakes);
    }

    [Fact]
    public void 分割_最小0でも0フレームのテイクは作らない_終了後の入力と2回目の終了は無視()
    {
        var sink = new RecordingSink();
        var splitter = new TakeSplitter(1, 0, 2, 10, 0, sink);
        splitter.Feed(Ramp(2));
        splitter.Finish();
        splitter.Finish();
        splitter.Feed(Ramp(4));
        Assert.Equal(new[] { "begin 1", "end 1 2 True" }, sink.Events);
    }

    [Fact]
    public void 分割_上限に達したら残りは捨てる()
    {
        var sink = new RecordingSink();
        var splitter = new TakeSplitter(1, 0, 2, 2, 0, sink);
        Assert.False(splitter.IsFull);
        splitter.Feed(Ramp(7));
        Assert.True(splitter.IsFull);
        Assert.Equal(new[] { "begin 1", "end 1 2 True", "begin 2", "end 2 2 True" }, sink.Events);
        splitter.Feed(Ramp(3));
        splitter.Finish();
        Assert.Equal(4, sink.Events.Count);
    }

    // ── CompSelection ──

    [Fact]
    public void 選択_引数の検査()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompSelection(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompSelection(10, 0));
        var s = new CompSelection(10, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Assign(0, 5, 0));
    }

    [Fact]
    public void 選択_真ん中を別テイクにすると3つに分かれる_元に戻すとまとまる()
    {
        var s = new CompSelection(100, 1);
        Assert.Single(s.Segments);
        Assert.True(s.Assign(30, 60, 2));
        Assert.Equal(new[] { new CompSegment(0, 30, 1), new CompSegment(30, 60, 2), new CompSegment(60, 100, 1) }, s.Segments);
        Assert.Equal(1, s.TakeAt(29));
        Assert.Equal(2, s.TakeAt(30));
        Assert.Equal(1, s.TakeAt(60));
        Assert.Equal(1, s.TakeAt(1000)); // 範囲外は最後の区間
        Assert.Equal(new[] { 1, 2 }, s.UsedTakes());
        Assert.True(s.Assign(30, 60, 1));
        Assert.Equal(new[] { new CompSegment(0, 100, 1) }, s.Segments);
        Assert.Equal(100, s.Segments[0].Length);
    }

    [Fact]
    public void 選択_逆向き_範囲外は収める_長さ0と変化なしはfalse()
    {
        var s = new CompSelection(100, 1);
        Assert.True(s.Assign(150, 80, 3));  // 80～100
        Assert.Equal(new[] { new CompSegment(0, 80, 1), new CompSegment(80, 100, 3) }, s.Segments);
        Assert.True(s.Assign(-20, 10, 2));  // 0～10
        Assert.Equal(new CompSegment(0, 10, 2), s.Segments[0]);
        Assert.False(s.Assign(50, 50, 2));
        Assert.False(s.Assign(200, 300, 2)); // 収めると長さ 0
        Assert.False(s.Assign(85, 95, 3));   // もともとテイク3
    }

    [Fact]
    public void 選択_複数の区間にまたがる上書き()
    {
        var s = new CompSelection(100, 1);
        s.Assign(10, 20, 2);
        s.Assign(40, 50, 3);
        s.Assign(15, 45, 4);
        Assert.Equal(
            new[] { new CompSegment(0, 10, 1), new CompSegment(10, 15, 2), new CompSegment(15, 45, 4), new CompSegment(45, 50, 3), new CompSegment(50, 100, 1) },
            s.Segments);
        Assert.Equal(new[] { 1, 2, 3, 4 }, s.UsedTakes());
    }

    [Fact]
    public void 選択_保存した区間から作る()
    {
        Assert.Equal(new[] { new CompSegment(0, 50, 2) }, CompSelection.FromSegments(50, null, 2).Segments);
        CompSelection s = CompSelection.FromSegments(50, new[] { new CompSegment(0, 20, 1), new CompSegment(20, 50, 0), new CompSegment(30, 40, 3) }, 2);
        Assert.Equal(new[] { new CompSegment(0, 20, 1), new CompSegment(20, 30, 2), new CompSegment(30, 40, 3), new CompSegment(40, 50, 2) }, s.Segments);
    }

    // ── CompRenderer ──

    [Fact]
    public void 完成版_引数の検査()
    {
        var takes = new Dictionary<int, float[]>();
        var sel = new CompSelection(4, 1);
        Assert.Throws<ArgumentNullException>(() => CompRenderer.Render(null!, 1, sel, 0));
        Assert.Throws<ArgumentNullException>(() => CompRenderer.Render(takes, 1, null!, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CompRenderer.Render(takes, 0, sel, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CompRenderer.Render(takes, 1, sel, -1));
    }

    [Fact]
    public void 完成版_クロスフェードなしは切り替えるだけ_無いテイクと短いテイクの先は無音()
    {
        var takes = new Dictionary<int, float[]>
        {
            [1] = new float[] { 1, 1, 1, 1, 1, 1, 1, 1 },
            [2] = new float[] { 2, 2, 2, 2, 2, 2 },   // 3 フレーム（ステレオ）
        };
        var sel = new CompSelection(4, 1);
        sel.Assign(1, 2, 3);  // 無いテイク
        sel.Assign(2, 4, 2);
        float[] output = CompRenderer.Render(takes, 2, sel, 0);
        Assert.Equal(new float[] { 1, 1, 0, 0, 2, 2, 0, 0 }, output);
    }

    [Fact]
    public void 完成版_境目をクロスフェードする()
    {
        var takes = new Dictionary<int, float[]> { [1] = Enumerable.Repeat(0f, 20).ToArray(), [2] = Enumerable.Repeat(1f, 20).ToArray() };
        var sel = new CompSelection(20, 1);
        sel.Assign(10, 20, 2);
        float[] output = CompRenderer.Render(takes, 1, sel, 4);   // 8～12 を混ぜる
        Assert.Equal(0f, output[7]);
        Assert.Equal(0.125f, output[8], 4);
        Assert.Equal(0.375f, output[9], 4);
        Assert.Equal(0.625f, output[10], 4);
        Assert.Equal(0.875f, output[11], 4);
        Assert.Equal(1f, output[12]);
    }

    [Fact]
    public void 完成版_短い区間ではクロスフェードを縮める_1フレームの区間と長さ1はしない()
    {
        var takes = new Dictionary<int, float[]> { [1] = Enumerable.Repeat(0f, 10).ToArray(), [2] = Enumerable.Repeat(1f, 10).ToArray() };
        var sel = new CompSelection(10, 1);
        sel.Assign(4, 8, 2);     // テイク2 は 4 フレーム → 片側 2 まで
        float[] output = CompRenderer.Render(takes, 1, sel, 100);
        Assert.Equal(0f, output[1]);
        Assert.Equal(0.125f, output[2], 4);
        Assert.Equal(0.875f, output[5], 4);

        var sel2 = new CompSelection(10, 1);
        sel2.Assign(5, 6, 2);    // 1 フレーム → 半分は 0 なので混ぜない
        Assert.Equal(1f, CompRenderer.Render(takes, 1, sel2, 100)[5]);
        Assert.Equal(1f, CompRenderer.Render(takes, 1, sel, 1)[4]); // 長さ 1 はクロスフェードなし
    }

    [Fact]
    public void 完成版_ミリ秒をフレームに()
    {
        Assert.Equal(480, CompRenderer.MsToFrames(10, 48000));
        Assert.Equal(0, CompRenderer.MsToFrames(-5, 48000));
    }

    // ── WaveformPeaks / CompGrid ──

    [Fact]
    public void 波形_区間ごとの最大値_短い音の残りは0_1を超えたら1()
    {
        float[] samples = { 0.1f, -0.5f, 0.2f, 0.3f, 2f, 0f };   // ステレオ 3 フレーム
        float[] peaks = WaveformPeaks.Compute(samples, 2, 6, 3);
        Assert.Equal(new[] { 0.5f, 1f, 0f }, peaks);
        Assert.Equal(new float[2], WaveformPeaks.Compute(samples, 2, 0, 2));
        Assert.Equal(new[] { 0.5f }, WaveformPeaks.Compute(samples, 2, 1, 1)); // 全体より長い音は先を見ない
        Assert.Throws<ArgumentNullException>(() => WaveformPeaks.Compute(null!, 1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => WaveformPeaks.Compute(samples, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => WaveformPeaks.Compute(samples, 1, 1, 0));
    }

    [Theory]
    [InlineData(0.26, 100, 0, 26)]
    [InlineData(0.26, 100, 10, 30)]
    [InlineData(0.24, 100, 10, 20)]
    [InlineData(-1, 100, 10, 0)]
    [InlineData(2, 100, 30, 90)]    // 長さが拍の倍数でないときは手前の拍（実際のループは拍の倍数）
    [InlineData(1, 100, 60, 100)]   // 120 にそろうが長さまで
    [InlineData(0.5, 100, 1, 50)]   // 1 以下はそろえない
    public void 位置とフレーム_拍にそろえる(double ratio, long length, long snap, long expected)
    {
        Assert.Equal(expected, CompGrid.RatioToFrame(ratio, length, snap));
    }

    // ── LoopPosition ──

    [Fact]
    public void 録音位置_カウントインとテイクと小節と拍()
    {
        Assert.Equal(new LoopPosition(true, 1, 1, 1), LoopPosition.From(-5, 8, 16, 2, 4));
        Assert.Equal(new LoopPosition(true, 1, 1, 4), LoopPosition.From(7, 8, 16, 2, 4));
        Assert.Equal(new LoopPosition(false, 1, 1, 1), LoopPosition.From(8, 8, 16, 2, 4));
        Assert.Equal(new LoopPosition(false, 1, 2, 2), LoopPosition.From(8 + 10, 8, 16, 2, 4));
        Assert.Equal(new LoopPosition(false, 3, 1, 1), LoopPosition.From(8 + 32, 8, 16, 2, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => LoopPosition.From(0, 0, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LoopPosition.From(0, 0, 1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LoopPosition.From(0, 0, 1, 1, 0));
    }

    // ── 音の部品 ──

    [Fact]
    public void クリック_小節の頭と拍で鳴る_上限の後は無音()
    {
        var click = new ClickSampleProvider(48000, 4800, 2, limitFrames: 7200);
        Assert.Equal(48000, click.WaveFormat.SampleRate);
        Assert.Equal(1, click.WaveFormat.Channels);
        var buffer = new float[19200];
        Assert.Equal(19200, click.Read(buffer));
        Assert.Equal(19200, click.Position);
        Assert.Equal(0f, buffer[0]);                // sin(0)
        Assert.NotEqual(0f, buffer[1]);             // 小節の頭（高い音）
        Assert.Equal(0f, buffer[2400]);             // 拍の途中は無音
        Assert.NotEqual(0f, buffer[4801]);          // 2拍目（低い音）
        Assert.NotEqual(buffer[1], buffer[4801]);
        Assert.All(buffer.Skip(7200), v => Assert.Equal(0f, v)); // 上限の後
        Assert.Throws<ArgumentOutOfRangeException>(() => new ClickSampleProvider(0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ClickSampleProvider(1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ClickSampleProvider(1, 1, 0));
    }

    [Fact]
    public void クリック_上限なしは鳴り続ける_クリックは拍より長くならない()
    {
        var click = new ClickSampleProvider(48000, 100, 4);   // クリック 30 ms＞1拍 100 フレーム
        var buffer = new float[500];
        click.Read(buffer);
        Assert.NotEqual(0f, buffer[401]);
        Assert.NotEqual(0f, buffer[99]);
    }

    [Fact]
    public void 繰り返し再生_前置きの無音のあとループする_短い音の残りは無音()
    {
        var p = new LoopingBufferProvider(new float[] { 1, 2, 3, 4 }, 1000, 2, 1, 3);
        Assert.Equal(1000, p.WaveFormat.SampleRate);
        Assert.Equal(2, p.WaveFormat.Channels);
        Assert.Equal(0, p.LoopRatio);
        var buffer = new float[12];
        Assert.Equal(12, p.Read(buffer));
        // 前置き1フレーム、ループ3フレーム（3フレーム目は音がないので無音）
        Assert.Equal(new float[] { 0, 0, 1, 2, 3, 4, 0, 0, 1, 2, 3, 4 }, buffer);
        Assert.Equal(6, p.Position);
        Assert.Equal(2 / 3.0, p.LoopRatio, 6);
        Assert.Throws<ArgumentNullException>(() => new LoopingBufferProvider(null!, 1, 1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoopingBufferProvider(new float[1], 1, 0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoopingBufferProvider(new float[1], 1, 1, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoopingBufferProvider(new float[1], 1, 1, 0, 0));
    }

    [Fact]
    public void 繰り返し再生_音がループより長ければ頭に戻る()
    {
        var p = new LoopingBufferProvider(new float[] { 1, 2, 3, 4 }, 1000, 1, 0, 2);
        var buffer = new float[5];
        p.Read(buffer);
        Assert.Equal(new float[] { 1, 2, 1, 2, 1 }, buffer);
    }

    [Fact]
    public void 読み込み_最大フレームまで_3チャンネル以上はステレオに()
    {
        var mono = new ArraySampleProvider(Enumerable.Range(0, 10000).Select(i => i / 10000f).ToArray(), 1000, 1);
        LoadedAudio a = AudioLoader.ReadAll(mono, 5000);
        Assert.Equal(5000, a.Frames);
        Assert.Equal(1000, a.SampleRate);
        Assert.Equal(1, a.Channels);

        var six = new ArraySampleProvider(Enumerable.Range(0, 12).Select(i => (float)i).ToArray(), 1000, 6);
        LoadedAudio b = AudioLoader.ReadAll(six, 100);
        Assert.Equal(2, b.Channels);
        Assert.Equal(new float[] { 0, 1, 6, 7 }, b.Samples);

        Assert.Empty(AudioLoader.ReadAll(new ArraySampleProvider(new float[4], 1000, 1), 0).Samples);
        Assert.Throws<ArgumentNullException>(() => AudioLoader.ReadAll(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioLoader.ReadAll(mono, -1));
    }

    [Fact]
    public void テイクフォルダ_ファイル名と1拍の長さ()
    {
        Assert.Equal("take_03.wav", TakeFolder.TakeFileName(3));
        Assert.Equal("take_12.wav", TakeFolder.TakeFileName(12));
        Assert.Equal(10, new TakeFolder { LoopFrames = 80, Bpm = 120, BeatsPerBar = 4, Bars = 2 }.BeatFrames);
        Assert.Equal(0, new TakeFolder { LoopFrames = 80, Bpm = 0, BeatsPerBar = 4, Bars = 2 }.BeatFrames);
        Assert.Equal(0, new TakeFolder { LoopFrames = 80, Bpm = 120, BeatsPerBar = 0, Bars = 2 }.BeatFrames);
        Assert.Equal(0, new TakeFolder { LoopFrames = 80, Bpm = 120, BeatsPerBar = 4, Bars = 0 }.BeatFrames);
    }

    internal static WaveFormat Float(int rate, int channels) => WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);
}
