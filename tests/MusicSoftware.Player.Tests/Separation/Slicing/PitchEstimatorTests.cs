using MusicSoftware.Player.Separation.Slicing;

namespace MusicSoftware.Player.Tests.Separation.Slicing;

/// <summary>1音の高さの見積もり。</summary>
public sealed class PitchEstimatorTests
{
    [Theory]
    [InlineData(110, 45)]
    [InlineData(440, 69)]
    [InlineData(82.41, 40)]
    [InlineData(261.63, 60)]
    public void サイン波の高さが分かる(double hz, int expected)
    {
        float[] audio = SliceTone.Silence(0.3);
        SliceTone.Note(audio, 0, hz, 0.3, decay: 0);
        Assert.Equal(expected, PitchEstimator.EstimateMidi(audio, SliceTone.SampleRate));
    }

    [Fact]
    public void 範囲より少し低い音は範囲の端の高さになる()
    {
        // 39Hz の周期（1131 サンプル）は調べる範囲（1103 まで）の外だが、端でもほぼ重なるので端の高さ（約 40Hz）とみなす
        float[] audio = SliceTone.Silence(0.3);
        SliceTone.Note(audio, 0, 39, 0.3, decay: 0);
        Assert.InRange(PitchEstimator.EstimateMidi(audio, SliceTone.SampleRate) ?? 0, 27, 28);
    }

    [Fact]
    public void 無音は分からない() =>
        Assert.Null(PitchEstimator.EstimateMidi(SliceTone.Silence(0.3), SliceTone.SampleRate));

    [Fact]
    public void 雑音は分からない()
    {
        float[] audio = SliceTone.Silence(0.3);
        SliceTone.Noise(audio, 0, 0.3, 0.5f);
        Assert.Null(PitchEstimator.EstimateMidi(audio, SliceTone.SampleRate));
    }

    [Fact]
    public void 短すぎると分からない()
    {
        float[] audio = SliceTone.Silence(0.02);
        SliceTone.Note(audio, 0, 440, 0.02, decay: 0);
        Assert.Null(PitchEstimator.EstimateMidi(audio, SliceTone.SampleRate));
    }

    [Fact]
    public void サンプリング周波数は正の数() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PitchEstimator.EstimateMidi(new float[10], 0));
}
