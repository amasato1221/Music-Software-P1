using MusicSoftware.Recorder.Tuning;

namespace MusicSoftware.Recorder.Tests;

/// <summary>PitchDetector / TunerReading / Tuner のテスト。</summary>
public class TuningTests
{
    [Theory]
    [InlineData(440.0, 48000)]
    [InlineData(82.41, 48000)]     // ギターの6弦 E2
    [InlineData(329.63, 44100)]    // E4
    [InlineData(1000.0, 48000)]
    public void 音程_サイン波の周波数を1パーセント以内で求める(double frequency, int rate)
    {
        float[] s = TestAudio.Sine(frequency, rate, 4096);
        double? detected = PitchDetector.Detect(s, rate);
        Assert.NotNull(detected);
        Assert.InRange(detected.Value, frequency * 0.99, frequency * 1.01);
    }

    [Fact]
    public void 音程_倍音を含んでも基本周波数を選ぶ()
    {
        const int rate = 48000;
        var s = new float[4096];
        for (int i = 0; i < s.Length; i++)
        {
            double t = i / (double)rate;
            s[i] = (float)(0.3 * Math.Sin(2 * Math.PI * 220 * t) + 0.3 * Math.Sin(2 * Math.PI * 440 * t) + 0.2 * Math.Sin(2 * Math.PI * 660 * t));
        }

        Assert.InRange(PitchDetector.Detect(s, rate)!.Value, 217.8, 222.2);
    }

    [Fact]
    public void 音程_無音や小さい音や直流はnull()
    {
        Assert.Null(PitchDetector.Detect(Enumerable.Repeat(0.5f, 4096).ToArray(), 48000));
        Assert.Null(PitchDetector.Detect(new float[4096], 48000));
        Assert.Null(PitchDetector.Detect(TestAudio.Sine(440, 48000, 4096, 1, 0.005f), 48000));
    }

    [Fact]
    public void 音程_雑音のように周期がない音はnull()
    {
        var random = new Random(1);
        float[] noise = Enumerable.Range(0, 4096).Select(_ => (float)(random.NextDouble() * 2 - 1)).ToArray();
        Assert.Null(PitchDetector.Detect(noise, 48000));
    }

    [Fact]
    public void 音程_サンプルが短すぎて調べられない_null()
    {
        Assert.Null(PitchDetector.Detect(TestAudio.Sine(440, 48000, 64), 48000));
    }

    [Fact]
    public void 音程_調べる範囲に周期がなければnull()
    {
        // 方形波に近い波形：調べる範囲（1000～1500Hz）に強い周期がない
        float[] low = TestAudio.Sine(100, 48000, 4096);
        Assert.Null(PitchDetector.Detect(low, 48000, 1000, 1500));
    }

    [Theory]
    [InlineData(0, 60, 1500)]
    [InlineData(48000, 0, 1500)]
    [InlineData(48000, 500, 400)]
    public void 音程_引数が正しくない_例外(int rate, double min, double max)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PitchDetector.Detect(new float[4096], rate, min, max));
    }

    [Theory]
    [InlineData(440.0, 69, "A4", 0.0)]
    [InlineData(445.0, 69, "A4", 19.56)]
    [InlineData(261.63, 60, "C4", 0.0)]
    [InlineData(452.0, 69, "A4", 46.58)]
    public void チューナー表示_周波数からノートとセント(double f, int note, string name, double cents)
    {
        TunerReading r = TunerReading.FromFrequency(f);
        Assert.Equal(note, r.Note);
        Assert.Equal(name, r.NoteName);
        Assert.Equal(cents, r.Cents, 1);
        Assert.Equal(f, r.Frequency);
    }

    [Fact]
    public void チューナー表示_0以下は例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TunerReading.FromFrequency(0));
    }

    [Fact]
    public void チューナー_窓の分たまったら解析して知らせる_ステレオは平均()
    {
        var readings = new List<TunerReading?>();
        var tuner = new Tuner(a => a());
        tuner.ReadingAvailable += (_, r) => readings.Add(r);
        float[] stereo = TestAudio.Sine(440, 48000, Tuner.WindowSize - 1, 2);
        tuner.Push(stereo, 2, 48000);
        Assert.Empty(readings);
        tuner.Push(TestAudio.Sine(440, 48000, 1, 2), 2, 48000);
        TunerReading? reading = Assert.Single(readings);
        Assert.Equal("A4", reading!.Value.NoteName);

        tuner.Push(new float[Tuner.WindowSize], 1, 48000);   // 無音 → null を知らせる
        Assert.Null(readings[1]);
    }

    [Fact]
    public void チューナー_前回の解析中なら飛ばす_購読がなくても動く()
    {
        var pending = new List<Action>();
        var tuner = new Tuner(pending.Add);
        tuner.Push(new float[Tuner.WindowSize * 2], 1, 48000);
        Assert.Single(pending);   // 2回目は前回が終わっていないので飛ばす
        pending[0]();             // 購読なしで解析を終える
        tuner.Push(new float[Tuner.WindowSize], 1, 48000);
        Assert.Equal(2, pending.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => tuner.Push(new float[2], 0, 48000));
    }

    [Fact]
    public async Task チューナー_既定はスレッドプールで解析する()
    {
        var tuner = new Tuner();
        var done = new TaskCompletionSource<TunerReading?>();
        tuner.ReadingAvailable += (_, r) => done.TrySetResult(r);
        tuner.Push(TestAudio.Sine(220, 48000, Tuner.WindowSize), 1, 48000);
        TunerReading? r = await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("A3", r!.Value.NoteName);
    }
}
