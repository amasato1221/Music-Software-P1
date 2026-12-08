using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Tests;

/// <summary>PitchDetector（音程の検出）のテスト（録音・エフェクトのチューナーから共通部品へ移動）。</summary>
public class PitchDetectorTests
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
}
