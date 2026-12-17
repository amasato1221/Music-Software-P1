using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Tests;

/// <summary>
/// 出口の音割れ防止（PeakLimiter、Issue #246）のテスト。
/// 判定・条件の組み合わせは docs/tests/共通基盤_テスト仕様書.md の網羅表を参照。
/// </summary>
public class PeakLimiterTests
{
    private const float Ceiling = PeakLimiter.DefaultCeiling;

    [Fact]
    public void 初期値は_有効で_上限は約マイナス0点3dB_戻す時間は100ミリ秒()
    {
        var limiter = new PeakLimiter(48000, 2);
        Assert.True(limiter.Enabled);
        Assert.Equal(1f, limiter.CurrentGain);
        Assert.Equal(-0.3, 20 * Math.Log10(limiter.Ceiling), 3);
        Assert.Equal(100, limiter.ReleaseMilliseconds);
    }

    /// <summary>作成時の範囲の確認（サンプリング周波数・チャンネル数・戻す時間の境界）</summary>
    [Theory]
    [InlineData(0, 2, 100.0, "sampleRate")]
    [InlineData(48000, 0, 100.0, "channels")]
    [InlineData(48000, 2, 0.0, "releaseMilliseconds")]
    [InlineData(48000, 2, -1.0, "releaseMilliseconds")]
    public void 範囲外の値は例外(int sampleRate, int channels, double releaseMs, string param)
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new PeakLimiter(sampleRate, channels, Ceiling, releaseMs));
        Assert.Equal(param, ex.ParamName);
    }

    /// <summary>
    /// 上限の判定「ceiling &gt; 0 &amp;&amp; ceiling &lt;= 1」の複数条件網羅。
    /// TT：0.5・1（正常）、FT：0・-0.1、TF：1.01、FF：NaN（どちらの比較も偽になる）。
    /// </summary>
    [Theory]
    [InlineData(0.5f, true)]
    [InlineData(1f, true)]
    [InlineData(1e-6f, true)]
    [InlineData(0f, false)]
    [InlineData(-0.1f, false)]
    [InlineData(1.01f, false)]
    [InlineData(float.NaN, false)]
    public void 上限は0より大きく1以下だけ作れる(float ceiling, bool valid)
    {
        if (valid)
        {
            Assert.Equal(ceiling, new PeakLimiter(48000, 2, ceiling).Ceiling);
        }
        else
        {
            var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new PeakLimiter(48000, 2, ceiling));
            Assert.Equal("ceiling", ex.ParamName);
        }
    }

    [Fact]
    public void 上限より小さい音は_何も変えない()
    {
        var limiter = new PeakLimiter(48000, 2);
        float[] samples = { 0.5f, -0.9f, Ceiling, -Ceiling, 0f, 0.1f };
        float[] expected = (float[])samples.Clone();
        limiter.Process(samples);
        Assert.Equal(expected, samples);
        Assert.Equal(1f, limiter.CurrentGain);
    }

    [Fact]
    public void 上限を超えた音は_そのフレームから上限ちょうどに下げ_左右は同じ倍率で下げる()
    {
        var limiter = new PeakLimiter(48000, 2);
        float[] samples = { 1.2f, -0.6f };
        limiter.Process(samples);
        Assert.Equal(Ceiling, samples[0], 6);
        Assert.Equal(-0.6f * Ceiling / 1.2f, samples[1], 6);   // 定位を変えない
        Assert.Equal(Ceiling / 1.2f, limiter.CurrentGain, 6);
    }

    [Fact]
    public void 負の大きな値も上限で下げる()
    {
        var limiter = new PeakLimiter(48000, 1);
        float[] samples = { -1.5f };
        limiter.Process(samples);
        Assert.Equal(-Ceiling, samples[0], 6);
    }

    [Fact]
    public void 下げたあとは_ゆっくり元へ戻り_戻す途中も上限を超えない()
    {
        var limiter = new PeakLimiter(48000, 1);
        var samples = new float[48000];
        samples[0] = 2f;   // 1回だけ大きな音
        for (int i = 1; i < samples.Length; i++)
        {
            samples[i] = 0.9f;   // 上限より少し小さい音が続く
        }

        limiter.Process(samples);
        Assert.Equal(Ceiling, samples[0], 6);

        // 直後はまだ下げたまま（急に戻すと音が揺れる）
        Assert.True(samples[1] < 0.9f * 0.6f);

        // 100ミリ秒（4800サンプル）で差が約 1/e、1秒後にはほぼ元どおり
        float gainAt100ms = samples[4800] / 0.9f;
        float expected = 1f - (1f - Ceiling / 2f) * (float)Math.Exp(-1);
        Assert.Equal(expected, gainAt100ms, 2);
        Assert.Equal(0.9f, samples[^1], 3);

        // 少しずつ大きくなり（減らない）、上限は超えない
        for (int i = 2; i < samples.Length; i++)
        {
            Assert.True(samples[i] >= samples[i - 1] - 1e-7f);
            Assert.True(samples[i] <= Ceiling);
        }
    }

    [Fact]
    public void 下げている途中に_もう少し小さい大音量が来ても_上限を超えない()
    {
        // 判定「target &lt; gain」が偽で、target が 1 より小さい場合（戻す先が 1 ではなく target）
        var limiter = new PeakLimiter(48000, 1, Ceiling, 0.001);   // すぐ戻る設定
        float[] samples = { 2f, 1.1f, 1.1f, 1.1f };
        limiter.Process(samples);
        Assert.Equal(Ceiling, samples[0], 6);
        for (int i = 1; i < samples.Length; i++)
        {
            Assert.True(samples[i] <= Ceiling + 1e-6f);
        }

        // すぐ戻る設定なので、最後はほぼ上限ちょうど（1.1 を上限まで下げる倍率）
        Assert.Equal(Ceiling, samples[3], 3);
    }

    [Fact]
    public void 処理をまたいでも_下げた状態を引き継ぐ()
    {
        var limiter = new PeakLimiter(48000, 1);
        limiter.Process(new[] { 2f });
        float[] next = { 0.5f };
        limiter.Process(next);
        Assert.True(next[0] < 0.5f);
    }

    [Fact]
    public void 無効のときは_何も変えず_下げていた分も持ち越さない()
    {
        var limiter = new PeakLimiter(48000, 2);
        limiter.Process(new[] { 2f, 2f });
        Assert.True(limiter.CurrentGain < 1f);

        limiter.Enabled = false;
        Assert.False(limiter.Enabled);
        float[] samples = { 1.5f, -1.5f };
        limiter.Process(samples);
        Assert.Equal(new[] { 1.5f, -1.5f }, samples);
        Assert.Equal(1f, limiter.CurrentGain);

        // 有効に戻すと、急に小さくならずに上限から働く
        limiter.Enabled = true;
        float[] small = { 0.5f, 0.5f };
        limiter.Process(small);
        Assert.Equal(new[] { 0.5f, 0.5f }, small);
    }

    [Fact]
    public void 長さがチャンネル数の倍数でなくても_最後の端数をフレームとして扱う()
    {
        var limiter = new PeakLimiter(48000, 2);
        float[] samples = { 0.1f, 0.1f, 1.5f };
        limiter.Process(samples);
        Assert.Equal(0.1f, samples[0]);
        Assert.Equal(Ceiling, samples[2], 6);
    }

    [Fact]
    public void 空の列は何もしない()
    {
        var limiter = new PeakLimiter(48000, 2);
        limiter.Process(Span<float>.Empty);
        Assert.Equal(1f, limiter.CurrentGain);
    }

    [Fact]
    public void Resetで下げた状態を元に戻す()
    {
        var limiter = new PeakLimiter(48000, 1);
        limiter.Process(new[] { 3f });
        limiter.Reset();
        Assert.Equal(1f, limiter.CurrentGain);
    }

    [Fact]
    public void 大きな音が続いても_出力は上限を超えない()
    {
        // 報告の曲（最大 +1.8dB）より大きい +6dB までのランダムな音
        var random = new Random(246);
        var limiter = new PeakLimiter(48000, 2);
        var samples = new float[48000 * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = (float)((random.NextDouble() * 2 - 1) * 2.0);
        }

        limiter.Process(samples);
        Assert.All(samples, v => Assert.True(Math.Abs(v) <= Ceiling + 1e-6f));
    }
}
