using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>EqualizerSampleProvider・EqualizerPresets・EqualizerBandViewModel のテスト（詳細設計書 4.5）。</summary>
public class EqualizerTests
{
    private static double MeasureRms(EqualizerSampleProvider eq, int reads = 4)
    {
        var buffer = new float[9600];
        double rms = 0;
        for (int i = 0; i < reads; i++)
        {
            eq.Read(buffer);
            rms = SineSource.Rms(buffer);   // 最後の1回（過渡応答が落ち着いた後）を使う
        }

        return rms;
    }

    [Fact]
    public void 作成_null_例外() => Assert.Throws<ArgumentNullException>(() => new EqualizerSampleProvider(null!));

    [Fact]
    public void 周波数は10バンド() =>
        Assert.Equal([31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000], EqualizerSampleProvider.Frequencies);

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public void バンド番号が範囲外_例外(int band)
    {
        var eq = new EqualizerSampleProvider(new SineSource(1000));
        Assert.Throws<ArgumentOutOfRangeException>(() => eq.GetGain(band));
        Assert.Throws<ArgumentOutOfRangeException>(() => eq.SetGain(band, 1));
    }

    [Theory]
    [InlineData(20f, 12f)]
    [InlineData(-20f, -12f)]
    [InlineData(5.5f, 5.5f)]
    public void ゲインは12dBに丸める(float input, float expected)
    {
        var eq = new EqualizerSampleProvider(new SineSource(1000));
        eq.SetGain(3, input);
        Assert.Equal(expected, eq.GetGain(3));
    }

    [Fact]
    public void 全バンド0_素通し()
    {
        var eq = new EqualizerSampleProvider(new SineSource(1000));
        var expected = new float[480];
        new SineSource(1000).Read(expected);
        var actual = new float[480];
        Assert.Equal(480, eq.Read(actual));
        Assert.Equal(expected, actual);
        for (int band = 0; band < 10; band++)
        {
            Assert.False(eq.IsBandActive(band));
        }
    }

    [Fact]
    public void 周波数1kHzを12dB上げる_1kHzのサイン波が約4倍()
    {
        double flat = MeasureRms(new EqualizerSampleProvider(new SineSource(1000)));
        var eq = new EqualizerSampleProvider(new SineSource(1000));
        eq.SetGain(5, 12);
        double boosted = MeasureRms(eq);
        Assert.InRange(boosted / flat, 3.5, 4.5);   // +12dB ≒ 3.98倍
    }

    [Fact]
    public void 使わない設定_ゲインがあっても素通し()
    {
        double flat = MeasureRms(new EqualizerSampleProvider(new SineSource(1000)));
        var eq = new EqualizerSampleProvider(new SineSource(1000)) { Enabled = false };
        eq.SetGain(5, 12);
        Assert.Equal(flat, MeasureRms(eq), 6);
    }

    [Fact]
    public void ナイキスト以上のバンドは処理しない()
    {
        var eq = new EqualizerSampleProvider(new SineSource(1000, sampleRate: 22050));
        eq.SetGain(8, 6);   // 8kHz < 11025Hz
        eq.SetGain(9, 6);   // 16kHz >= 11025Hz
        eq.Read(new float[64]);
        Assert.True(eq.IsBandActive(8));
        Assert.False(eq.IsBandActive(9));
    }

    [Fact]
    public void ゲインを0に戻すと処理をやめ_再び上げると使い直す()
    {
        var eq = new EqualizerSampleProvider(new SineSource(1000));
        eq.SetGain(5, 6);
        eq.Read(new float[64]);
        Assert.True(eq.IsBandActive(5));
        eq.SetGain(5, 3);          // 有効のまま係数だけ変更
        eq.Read(new float[64]);
        Assert.True(eq.IsBandActive(5));
        eq.SetGain(5, 0);
        eq.Read(new float[64]);
        Assert.False(eq.IsBandActive(5));
        eq.SetGain(5, 12);         // 再び有効（内部状態を消して使う）
        Assert.InRange(MeasureRms(eq) / MeasureRms(new EqualizerSampleProvider(new SineSource(1000))), 3.5, 4.5);
    }

    [Fact]
    public void 形式は入力と同じ()
    {
        var source = new SineSource(1000, 44100, 1);
        Assert.Same(source.WaveFormat, new EqualizerSampleProvider(source).WaveFormat);
    }

    // ── プリセット ──

    [Fact]
    public void プリセット_9種類_フラットが先頭()
    {
        Assert.Equal(
            ["フラット", "ロック", "ポップ", "ジャズ", "クラシック", "ダンス", "低音強調", "高音強調", "ボーカル"],
            EqualizerPresets.Names);
    }

    [Fact]
    public void プリセット_取得は複製_元は変わらない()
    {
        Assert.True(EqualizerPresets.TryGet("ロック", out float[] gains));
        Assert.Equal(10, gains.Length);
        Assert.Equal(5, gains[0]);
        gains[0] = 99;
        EqualizerPresets.TryGet("ロック", out float[] again);
        Assert.Equal(5, again[0]);
    }

    [Theory]
    [InlineData("ない名前")]
    [InlineData(null)]
    public void プリセット_見つからない_falseと全0(string? name)
    {
        Assert.False(EqualizerPresets.TryGet(name, out float[] gains));
        Assert.All(gains, g => Assert.Equal(0, g));
        Assert.Equal(10, gains.Length);
    }

    // ── バンドの ViewModel ──

    [Theory]
    [InlineData(0, "31")]
    [InlineData(4, "500")]
    [InlineData(5, "1k")]
    [InlineData(9, "16k")]
    public void バンド表示名(int index, string label) =>
        Assert.Equal(label, new EqualizerBandViewModel(index, (_, _) => { }).Label);

    [Fact]
    public void バンド_変わったときだけ通知_丸める()
    {
        var calls = new List<(int, float)>();
        var band = new EqualizerBandViewModel(2, (i, g) => calls.Add((i, g)));
        band.Gain = 30;
        band.Gain = 12;
        band.Gain = -3;
        Assert.Equal([(2, 12f), (2, -3f)], calls);
        Assert.Equal(2, band.Index);
    }

    [Fact]
    public void バンド_処理がnull_例外() =>
        Assert.Throws<ArgumentNullException>(() => new EqualizerBandViewModel(0, null!));
}
