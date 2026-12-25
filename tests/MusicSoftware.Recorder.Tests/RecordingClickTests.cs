using MusicSoftware.Core.Services;
using MusicSoftware.Recorder.Recording;

namespace MusicSoftware.Recorder.Tests;

/// <summary>
/// 通常録音のメトロノーム・カウントイン（Issue #178）のロジックのテスト：
/// RecordingClickSettings、SongTempoMatcher、RecordingSession の頭を捨てる仕組み。
/// </summary>
public class RecordingClickTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeFileSystem _files = new();

    public void Dispose() => _temp.Dispose();

    private static float[] Constant(int frames, float value, int channels = 2) => Enumerable.Repeat(value, frames * channels).ToArray();

    // ── RecordingClickSettings ──

    [Fact]
    public void 設定_既定値は今までどおりの録音()
    {
        var s = new RecordingClickSettings();
        Assert.False(s.MetronomeEnabled);
        Assert.Equal(0, s.CountInBars);
        Assert.Equal(120, s.Bpm);
        Assert.Equal(4, s.BeatsPerBar);
        Assert.False(s.UsesClick);
    }

    [Theory]
    // カウントイン, テンポ, 拍数 → 収めた値（下限より下・範囲内・上限より上）
    [InlineData(-1, 10, 1, 0, 40, 2)]
    [InlineData(1, 100, 3, 1, 100, 3)]
    [InlineData(5, 999, 9, 2, 240, 7)]
    public void 設定_範囲外の値は範囲内に収める_メトロノームはそのまま(int countIn, int bpm, int beats, int expCountIn, int expBpm, int expBeats)
    {
        var s = new RecordingClickSettings { MetronomeEnabled = true, CountInBars = countIn, Bpm = bpm, BeatsPerBar = beats };
        RecordingClickSettings n = s.Normalized();
        Assert.NotSame(s, n);
        Assert.True(n.MetronomeEnabled);
        Assert.Equal(expCountIn, n.CountInBars);
        Assert.Equal(expBpm, n.Bpm);
        Assert.Equal(expBeats, n.BeatsPerBar);
    }

    [Theory]
    // メトロノーム, カウントインあり → 音を使うか（複数条件網羅）
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void 設定_音を使うのはメトロノームかカウントインのどちらかがあるとき(bool metronome, bool countIn, bool expected)
    {
        var s = new RecordingClickSettings { MetronomeEnabled = metronome, CountInBars = countIn ? 1 : 0 };
        Assert.Equal(expected, s.UsesClick);
    }

    [Fact]
    public void 設定_拍とカウントインのフレーム数()
    {
        var s = new RecordingClickSettings { Bpm = 120, BeatsPerBar = 3, CountInBars = 2 };
        Assert.Equal(24000, s.BeatFrames(48000));
        Assert.Equal(24000 * 3 * 2, s.CountInFrames(48000));
        Assert.Equal(22050, s.BeatFrames(44100));
    }

    [Theory]
    // メトロノーム, カウントイン, 遅れ(ms) → 捨てるフレーム数（48kHz、240BPM 2拍子：1小節 24000）
    [InlineData(false, 0, 10.0, 0)]        // 音を使わない → 遅れがあっても捨てない
    [InlineData(true, 0, 10.0, 480)]       // メトロノームだけ → 遅れの分だけ
    [InlineData(false, 1, 10.0, 24480)]    // カウントインだけ → カウントイン＋遅れ
    [InlineData(true, 2, 0.0, 48000)]      // 遅れ 0 → カウントインの分だけ
    [InlineData(true, 1, -5.0, 24000)]     // 遅れが負 → 0 とみなす
    public void 設定_頭で捨てるフレーム数(bool metronome, int countIn, double latencyMs, long expected)
    {
        var s = new RecordingClickSettings { MetronomeEnabled = metronome, CountInBars = countIn, Bpm = 240, BeatsPerBar = 2 };
        Assert.Equal(expected, s.LeadInFrames(48000, latencyMs));
    }

    [Theory]
    // 経過フレーム → 小節-拍（240BPM 2拍子 2小節、1拍 12000）
    [InlineData(-100, 1, 1)]     // 負は頭
    [InlineData(0, 1, 1)]
    [InlineData(11999, 1, 1)]
    [InlineData(12000, 1, 2)]
    [InlineData(24000, 2, 1)]
    [InlineData(47999, 2, 2)]
    [InlineData(60000, 2, 2)]    // カウントインを過ぎても最後の拍のまま（遅れの分を捨てている間）
    public void 設定_カウントイン中の位置(long elapsed, int bar, int beat)
    {
        var s = new RecordingClickSettings { CountInBars = 2, Bpm = 240, BeatsPerBar = 2 };
        Assert.Equal((bar, beat), s.CountInPosition(elapsed, 48000));
    }

    [Fact]
    public void 設定_カウントインなしの位置は1拍目()
    {
        var s = new RecordingClickSettings { CountInBars = 0, Bpm = 240, BeatsPerBar = 2 };
        Assert.Equal((1, 1), s.CountInPosition(99999, 48000));
    }

    // ── SongTempoMatcher ──

    [Fact]
    public void 曲のテンポ_読めない_合わせない()
    {
        SongTempoMatchResult r = SongTempoMatcher.Match(null, 100, 3);
        Assert.Equal(new SongTempoMatchResult(false, 100, 3, SongTempoMatcher.UnavailableMessage), r);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0.0)]
    [InlineData(-120.0)]
    public void 曲のテンポ_おかしな値_合わせない(double bpm)
    {
        SongTempoMatchResult r = SongTempoMatcher.Match(new SongTempo(bpm, 4, 4), 100, 3);
        Assert.False(r.Applied);
        Assert.Equal(100, r.Bpm);
        Assert.Equal(3, r.BeatsPerBar);
    }

    [Theory]
    // 曲のテンポ → 録音のテンポ・範囲外の説明があるか
    [InlineData(128.0, 128, false)]
    [InlineData(97.5, 98, false)]      // 四捨五入
    [InlineData(97.4, 97, false)]
    [InlineData(20.0, 40, true)]       // 下限より下
    [InlineData(300.0, 240, true)]     // 上限より上
    [InlineData(40.0, 40, false)]      // 境界
    [InlineData(240.0, 240, false)]
    public void 曲のテンポ_整数に丸めて範囲に収める(double songBpm, int expected, bool clamped)
    {
        SongTempoMatchResult r = SongTempoMatcher.Match(new SongTempo(songBpm, 4, 4), 100, 3);
        Assert.True(r.Applied);
        Assert.Equal(expected, r.Bpm);
        Assert.StartsWith($"曲のテンポ {expected} に合わせました", r.Message);
        Assert.Equal(clamped, r.Message.Contains("録音のテンポは 40〜240 です"));
    }

    [Theory]
    // 拍子 → 拍数（合わせられないときは今の 5 のまま）・拍子を変えたか
    [InlineData(4, 4, 4, true)]
    [InlineData(3, 4, 3, true)]
    [InlineData(6, 8, 3, true)]     // 8分の6 → 4分音符 3 拍
    [InlineData(2, 2, 4, true)]     // 2分の2 → 4 拍
    [InlineData(7, 4, 7, true)]     // 上限
    [InlineData(2, 4, 2, true)]     // 下限
    [InlineData(7, 8, 5, false)]    // 4分音符に直せない
    [InlineData(1, 4, 5, false)]    // 2 拍より少ない
    [InlineData(4, 2, 5, false)]    // 7 拍より多い（8 拍）
    [InlineData(4, 0, 5, false)]    // 分母が 0
    public void 曲のテンポ_拍子は4分音符の拍に直せるときだけ合わせる(int numerator, int denominator, int expected, bool changed)
    {
        SongTempoMatchResult r = SongTempoMatcher.Match(new SongTempo(120, numerator, denominator), 120, 5);
        Assert.True(r.Applied);
        Assert.Equal(expected, r.BeatsPerBar);
        Assert.Equal(changed, r.Message.Contains($"拍子は {expected} 拍にしました"));
        Assert.Equal(!changed, r.Message.Contains($"拍子 {numerator}/{denominator} は4分音符 2〜7 拍に直せないため"));
    }

    // ── RecordingSession の頭を捨てる仕組み ──

    [Fact]
    public async Task 録音_頭を捨てる_何回かに分けて届いても続きから書く()
    {
        string path = _temp.File("a.wav");
        using var session = new RecordingSession(_files);
        session.Start(path, new RecordingFormat(48000, 16, 2), 2, 1000);
        Assert.Equal(1000, session.LeadInFrames);
        Assert.Equal(1000, session.LeadInRemainingFrames);
        Assert.True(session.IsInLeadIn);

        session.Write(Constant(600, 0.9f));     // 全部捨てる
        Assert.Equal(400, session.LeadInRemainingFrames);
        Assert.Equal(TimeSpan.Zero, session.Elapsed);
        Assert.True(session.IsInLeadIn);

        session.Write(Constant(400, 0.9f));     // ちょうど捨て終わる（書く分は 0）
        Assert.Equal(0, session.LeadInRemainingFrames);
        Assert.False(session.IsInLeadIn);
        Assert.Equal(TimeSpan.Zero, session.Elapsed);

        session.Write(Constant(480, 0.25f));
        Assert.Equal(TimeSpan.FromMilliseconds(10), session.Elapsed);
        await session.StopAsync();
        Assert.False(session.IsInLeadIn);

        (float[] samples, _) = TestAudio.ReadWav(path);
        Assert.Equal(480 * 2, samples.Length);
        Assert.All(samples, v => Assert.Equal(0.25f, v, 0.001f));
    }

    [Fact]
    public async Task 録音_捨てる途中で書き始める_境目から後だけ残る()
    {
        string path = _temp.File("b.wav");
        using var session = new RecordingSession(_files);
        session.Start(path, new RecordingFormat(48000, 16, 1), 2, 100);
        float[] data = Constant(100, 0.9f).Concat(Constant(50, 0.25f)).ToArray();
        session.Write(data);   // ステレオ入力→モノラルのファイル
        Assert.Equal(0, session.LeadInRemainingFrames);
        await session.StopAsync();

        (float[] samples, _) = TestAudio.ReadWav(path);
        Assert.Equal(50, samples.Length);
        Assert.All(samples, v => Assert.Equal(0.25f, v, 0.001f));
    }

    [Fact]
    public async Task 録音_捨てない既定は今までどおり()
    {
        string path = _temp.File("c.wav");
        using var session = new RecordingSession(_files);
        session.Start(path, new RecordingFormat(48000, 16, 2), 2);
        Assert.Equal(0, session.LeadInFrames);
        Assert.False(session.IsInLeadIn);
        session.Write(Constant(10, 0.25f));
        await session.StopAsync();
        Assert.Equal(20, TestAudio.ReadWav(path).Samples.Length);
    }

    [Fact]
    public async Task 録音_止めた後は捨てる途中でもカウントイン中ではない()
    {
        using var session = new RecordingSession(_files);
        session.Start(_temp.File("d.wav"), new RecordingFormat(48000, 16, 2), 2, 1000);
        await session.StopAsync();
        Assert.Equal(1000, session.LeadInRemainingFrames);
        Assert.False(session.IsInLeadIn);
    }

    [Fact]
    public void 録音_捨てるフレーム数が負_例外()
    {
        using var session = new RecordingSession(_files);
        Assert.Throws<ArgumentOutOfRangeException>(() => session.Start(_temp.File("e.wav"), RecordingFormat.Default, 2, -1));
        Assert.Equal(RecordingState.Stopped, session.State);
    }
}
