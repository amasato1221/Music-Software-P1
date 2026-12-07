using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>RateSampleProvider・SpeedPitchSampleProvider のテスト（キーと速度の調整）。</summary>
public class SpeedPitchTests
{
    /// <summary>ゼロ交差の回数（周波数のおおよその比較に使う）。</summary>
    private static int ZeroCrossings(ReadOnlySpan<float> stereo)
    {
        int count = 0;
        for (int i = 2; i < stereo.Length; i += 2)
        {
            if ((stereo[i - 2] < 0) != (stereo[i] < 0))
            {
                count++;
            }
        }

        return count;
    }

    // ── RateSampleProvider ──

    [Fact]
    public void 再サンプリング_作成null_例外() =>
        Assert.Throws<ArgumentNullException>(() => new RateSampleProvider(null!));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void 再サンプリング_倍率が0以下_例外(double rate) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new RateSampleProvider(new RampSource(10)).Rate = rate);

    [Fact]
    public void 再サンプリング_等倍_そのまま_形式も同じ()
    {
        var source = new RampSource(10);
        var rate = new RateSampleProvider(source);
        Assert.Same(source.WaveFormat, rate.WaveFormat);
        Assert.Equal(1.0, rate.Rate);
        var buffer = new float[6];
        Assert.Equal(6, rate.Read(buffer));
        Assert.Equal([0f, 1000f, 1f, 1001f, 2f, 1002f], buffer);
    }

    [Fact]
    public void 再サンプリング_2倍_1つおき()
    {
        var rate = new RateSampleProvider(new RampSource(100)) { Rate = 2 };
        var buffer = new float[6];
        rate.Read(buffer);
        Assert.Equal([0f, 1000f, 2f, 1002f, 4f, 1004f], buffer);
    }

    [Fact]
    public void 再サンプリング_半分_間を補間()
    {
        var rate = new RateSampleProvider(new RampSource(100)) { Rate = 0.5 };
        var buffer = new float[8];
        rate.Read(buffer);
        Assert.Equal([0f, 1000f, 0.5f, 1000.5f, 1f, 1001f, 1.5f, 1001.5f], buffer);
    }

    [Fact]
    public void 再サンプリング_内部の容量を超えても続けて読める()
    {
        int total = RateSampleProvider.CapacityFrames * 3;
        var rate = new RateSampleProvider(new RampSource(total, channels: 1)) { Rate = 1 };
        var all = new List<float>();
        var buffer = new float[1000];
        int read;
        while ((read = rate.Read(buffer)) > 0)
        {
            all.AddRange(buffer.AsSpan(0, read).ToArray());
        }

        Assert.Equal(total, all.Count);
        Assert.Equal(Enumerable.Range(0, total).Select(i => (float)i), all);
    }

    [Fact]
    public void 再サンプリング_終わり_最後のフレームは補間せず_その後0()
    {
        var rate = new RateSampleProvider(new RampSource(3)) { Rate = 0.5 };
        var buffer = new float[20];
        // 位置 0, 0.5, 1, 1.5 は補間、2 と 2.5 は次がないので最後のフレームのまま → 6フレーム
        Assert.Equal(12, rate.Read(buffer));
        Assert.Equal([1.5f, 1001.5f, 2f, 1002f, 2f, 1002f], buffer[6..12]);
        Assert.Equal(0, rate.Read(buffer));
    }

    [Fact]
    public void 再サンプリング_リセット_ためた分を捨てる()
    {
        var source = new RampSource(10000, channels: 1);
        var rate = new RateSampleProvider(source);
        rate.Read(new float[2]);
        rate.Reset();
        var buffer = new float[1];
        rate.Read(buffer);
        Assert.Equal(source.FramesRead - RateSampleProvider.CapacityFrames, buffer[0]);   // 新しく読んだ先頭
    }

    // ── SpeedPitchSampleProvider ──

    [Fact]
    public void キー速度_作成null_例外() =>
        Assert.Throws<ArgumentNullException>(() => new SpeedPitchSampleProvider(null!));

    [Theory]
    [InlineData(-20, -12)]
    [InlineData(20, 12)]
    [InlineData(3, 3)]
    public void キー_12半音に丸める(int input, int expected) =>
        Assert.Equal(expected, new SpeedPitchSampleProvider(new RampSource(1)) { Semitones = input }.Semitones);

    [Theory]
    [InlineData(0.1, 0.5)]
    [InlineData(5, 2)]
    [InlineData(1.25, 1.25)]
    public void 速度_範囲に丸める(double input, double expected) =>
        Assert.Equal(expected, new SpeedPitchSampleProvider(new RampSource(1)) { Speed = input }.Speed);

    [Theory]
    [InlineData(12, 1.0, 2.0)]
    [InlineData(0, 2.0, 0.5)]
    [InlineData(-12, 0.5, 1.0)]
    public void ピッチシフターの倍率(int semitones, double speed, double expected) =>
        Assert.Equal(expected, SpeedPitchSampleProvider.PitchFactor(semitones, speed), 9);

    /// <summary>通り道の判定。条件 A=キー0、B=速度1 の複数条件網羅と、打ち消し合う場合。</summary>
    [Theory]
    [InlineData(0, 1.0, SpeedPitchPath.Bypass)]     // 真・真
    [InlineData(0, 1.5, SpeedPitchPath.Shift)]      // 真・偽
    [InlineData(3, 1.0, SpeedPitchPath.Shift)]      // 偽・（評価されない）
    [InlineData(3, 1.5, SpeedPitchPath.Shift)]      // 偽・（評価されない）
    [InlineData(12, 2.0, SpeedPitchPath.RateOnly)]  // 速度で上がった高さがちょうど指定のキー
    [InlineData(-12, 0.5, SpeedPitchPath.RateOnly)]
    public void 通り道の判定(int semitones, double speed, SpeedPitchPath expected) =>
        Assert.Equal(expected, SpeedPitchSampleProvider.ChoosePath(semitones, speed));

    [Fact]
    public void 標準_元の音をそのまま通す()
    {
        var source = new RampSource(100);
        var sp = new SpeedPitchSampleProvider(source);
        Assert.Same(source.WaveFormat, sp.WaveFormat);
        var buffer = new float[4];
        Assert.Equal(4, sp.Read(buffer));
        Assert.Equal([0f, 1000f, 1f, 1001f], buffer);
        Assert.Equal(SpeedPitchPath.Bypass, sp.LastPath);
    }

    [Fact]
    public void 再サンプリングだけ_2倍速で1オクターブ上()
    {
        var source = new RampSource(100);
        var sp = new SpeedPitchSampleProvider(source) { Semitones = 12, Speed = 2 };
        var buffer = new float[4];
        sp.Read(buffer);
        Assert.Equal([0f, 1000f, 2f, 1002f], buffer);
        Assert.Equal(SpeedPitchPath.RateOnly, sp.LastPath);
    }

    [Fact]
    public void キーを上げる_テンポはそのまま高さが上がる()
    {
        var plain = new float[48000 * 2];
        new SineSource(440).Read(plain);
        var sp = new SpeedPitchSampleProvider(new SineSource(440)) { Semitones = 12 };
        var shifted = new float[48000 * 2];
        int read = sp.Read(shifted);

        Assert.Equal(shifted.Length, read);   // 同じ時間分の音が出る（テンポは同じ）
        Assert.Equal(SpeedPitchPath.Shift, sp.LastPath);
        // 処理の遅れの後ろ半分で比べる。1オクターブ上 ≒ ゼロ交差が約2倍
        double ratio = (double)ZeroCrossings(shifted.AsSpan(48000)) / ZeroCrossings(plain.AsSpan(48000));
        Assert.InRange(ratio, 1.8, 2.2);
    }

    [Fact]
    public void 速度を上げる_キーはそのまま元の音を多く読む()
    {
        var source = new RampSource(48000 * 10);
        var sp = new SpeedPitchSampleProvider(source) { Speed = 1.5 };
        sp.Read(new float[48000 * 2]);
        Assert.Equal(SpeedPitchPath.Shift, sp.LastPath);
        Assert.InRange(source.FramesRead, 48000 * 1.4, 48000 * 1.6);

        var sine = new SpeedPitchSampleProvider(new SineSource(440)) { Speed = 1.5 };
        var plain = new float[48000 * 2];
        new SineSource(440).Read(plain);
        var fast = new float[48000 * 2];
        sine.Read(fast);
        double ratio = (double)ZeroCrossings(fast.AsSpan(48000)) / ZeroCrossings(plain.AsSpan(48000));
        Assert.InRange(ratio, 0.9, 1.1);
    }

    [Fact]
    public void 通り道が変わるとためた分を捨てる_リセット()
    {
        var source = new RampSource(100000);
        var sp = new SpeedPitchSampleProvider(source) { Semitones = 12, Speed = 2 };
        sp.Read(new float[4]);              // RateOnly：内部にためる
        sp.Semitones = 0;
        sp.Speed = 1;
        var buffer = new float[2];
        sp.Read(buffer);                    // Bypass に戻る（元の音の続き）
        Assert.Equal(SpeedPitchPath.Bypass, sp.LastPath);
        Assert.Equal(source.FramesRead - 1, buffer[0]);
        sp.Read(buffer);                    // 同じ通り道のまま
        sp.Reset();
        Assert.Equal(SpeedPitchPath.Bypass, sp.LastPath);
    }
}
