using MusicSoftware.Recorder.Tuning;

namespace MusicSoftware.Recorder.Tests;

/// <summary>TunerReading / Tuner のテスト（PitchDetector のテストは共通部品へ移動：Audio.Tests の PitchDetectorTests）。</summary>
public class TuningTests
{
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
