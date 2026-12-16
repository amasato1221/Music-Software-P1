using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Cut;
using MusicSoftware.AudioEdit.Tests.Fakes;

namespace MusicSoftware.AudioEdit.Tests.Cut;

/// <summary>CutOperation・SilenceTrimmer（切り貼りの計算、Issue #170）のテスト。</summary>
public sealed class CutOperationTests
{
    /// <summary>フレーム番号を値にした音（左＝番号、右＝－番号）。</summary>
    private static AudioClip Numbers(int frames)
    {
        var data = new float[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            data[f * 2] = f;
            data[f * 2 + 1] = -f;
        }

        return AudioClip.FromStereo(data);
    }

    private static float[] Left(AudioClip clip) => Enumerable.Range(0, clip.FrameCount).Select(f => clip.Get(f, 0)).ToArray();

    [Fact]
    public void 範囲だけ残す()
    {
        AudioClip result = new CutOperation(CutKind.KeepRange, 2, 5).Apply(Numbers(8));
        Assert.Equal(new float[] { 2, 3, 4 }, Left(result));
        Assert.Equal(-3, result.Get(1, 1));
    }

    [Fact]
    public void 範囲を消して詰める()
    {
        AudioClip result = new CutOperation(CutKind.DeleteRange, 2, 5).Apply(Numbers(8));
        Assert.Equal(new float[] { 0, 1, 5, 6, 7 }, Left(result));
        Assert.Equal(-5, result.Get(2, 1));
    }

    [Fact]
    public void 範囲を無音にする_長さは同じ()
    {
        AudioClip result = new CutOperation(CutKind.SilenceRange, 2, 5).Apply(Numbers(8));
        Assert.Equal(new float[] { 0, 1, 0, 0, 0, 5, 6, 7 }, Left(result));
    }

    [Fact]
    public void フェードインとフェードアウト()
    {
        AudioClip clip = TestClips.Constant(10, 1f);
        AudioClip fadeIn = new CutOperation(CutKind.FadeIn, 2, 7).Apply(clip);
        Assert.Equal(new[] { 1f, 1f, 0f, 0.25f, 0.5f, 0.75f, 1f, 1f, 1f, 1f }, Left(fadeIn));
        Assert.Equal(0.5f, fadeIn.Get(4, 1));
        AudioClip fadeOut = new CutOperation(CutKind.FadeOut, 2, 7).Apply(clip);
        Assert.Equal(new[] { 1f, 1f, 1f, 0.75f, 0.5f, 0.25f, 0f, 1f, 1f, 1f }, Left(fadeOut));
    }

    [Fact]
    public void 一フレームのフェードは端の値()
    {
        AudioClip clip = TestClips.Constant(3, 1f);
        Assert.Equal(1f, new CutOperation(CutKind.FadeIn, 1, 2).Apply(clip).Get(1, 0));
        Assert.Equal(0f, new CutOperation(CutKind.FadeOut, 1, 2).Apply(clip).Get(1, 0));
    }

    [Fact]
    public void 音量をそろえると範囲の一番大きい所がマイナス1dB()
    {
        AudioClip clip = TestClips.Ramp(10, 0.01f);   // 0～0.09
        AudioClip result = new CutOperation(CutKind.Normalize, 0, 5).Apply(clip);
        float target = (float)Math.Pow(10, -1.0 / 20);
        Assert.Equal(target, Math.Abs(result.Get(4, 0)), 4);
        Assert.Equal(target / 2, Math.Abs(result.Get(2, 0)), 4);
        Assert.Equal(clip.Get(7, 0), result.Get(7, 0));   // 範囲の外は変えない
    }

    [Fact]
    public void 無音とそろっている範囲の音量は変えない()
    {
        AudioClip silent = TestClips.Constant(10, 0f);
        Assert.Same(silent, new CutOperation(CutKind.Normalize, 0, 10).Apply(silent));
        AudioClip done = TestClips.Constant(10, (float)Math.Pow(10, -1.0 / 20));
        Assert.Same(done, new CutOperation(CutKind.Normalize, 0, 10).Apply(done));
    }

    /// <summary>範囲を音の長さに収める（始まり・終わりの両方、空の範囲）。</summary>
    [Theory]
    [InlineData(-5, 3, 3)]     // 始まりが前 → 0 から
    [InlineData(6, 100, 2)]    // 終わりが後ろ → 最後まで（6・7）
    [InlineData(-5, 100, 8)]   // 両方
    public void 範囲は音の長さに収める(int start, int end, int kept)
    {
        Assert.Equal(kept, new CutOperation(CutKind.KeepRange, start, end).Apply(Numbers(8)).FrameCount);
    }

    [Theory]
    [InlineData(3, 3)]     // 幅 0
    [InlineData(5, 2)]     // 逆
    [InlineData(20, 30)]   // 音の外
    public void 空の範囲は元の音のまま(int start, int end)
    {
        AudioClip clip = Numbers(8);
        foreach (CutKind kind in Enum.GetValues<CutKind>())
        {
            Assert.Same(clip, new CutOperation(kind, start, end).Apply(clip));
        }
    }

    [Fact]
    public void 順にかける_引数()
    {
        AudioClip clip = Numbers(10);
        AudioClip result = CutOperation.ApplyAll(clip, new[]
        {
            new CutOperation(CutKind.KeepRange, 2, 8),   // 2..7
            new CutOperation(CutKind.DeleteRange, 0, 2), // 4..7
        });
        Assert.Equal(new float[] { 4, 5, 6, 7 }, Left(result));
        Assert.Same(clip, CutOperation.ApplyAll(clip, Array.Empty<CutOperation>()));
        Assert.Throws<ArgumentNullException>(() => CutOperation.ApplyAll(null!, Array.Empty<CutOperation>()));
        Assert.Throws<ArgumentNullException>(() => CutOperation.ApplyAll(clip, null!));
        Assert.Throws<ArgumentNullException>(() => new CutOperation(CutKind.KeepRange, 0, 1).Apply(null!));
    }

    // ───────────── SilenceTrimmer ─────────────

    /// <summary>無音 1 秒・音 1 秒・無音 1 秒（音は右だけのこともある）。</summary>
    private static AudioClip SilenceToneSilence(bool rightOnly = false)
    {
        int rate = AudioClip.SampleRate;
        var data = new float[rate * 3 * 2];
        for (int f = rate; f < rate * 2; f++)
        {
            data[f * 2 + 1] = 0.5f;
            if (!rightOnly)
            {
                data[f * 2] = 0.5f;
            }
        }

        return AudioClip.FromStereo(data);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // 右だけ鳴っていても音とみなす
    public void 前後の無音を見つけ_余白を残す(bool rightOnly)
    {
        int rate = AudioClip.SampleRate;
        (int start, int end) = SilenceTrimmer.FindContent(SilenceToneSilence(rightOnly))!.Value;
        Assert.Equal(rate - rate / 20, start);
        Assert.Equal(rate * 2 + rate / 20, end);
    }

    [Fact]
    public void 余白は音の端で止まる_マイナスは0()
    {
        AudioClip clip = TestClips.Constant(100, 0.5f);
        Assert.Equal((0, 100), SilenceTrimmer.FindContent(clip)!.Value);
        Assert.Equal((0, 100), SilenceTrimmer.FindContent(clip, marginMilliseconds: -10)!.Value);
    }

    [Fact]
    public void しきい値より小さい音は無音_全部無音ならnull()
    {
        Assert.Null(SilenceTrimmer.FindContent(TestClips.Constant(100, 0.001f)));   // -60 dB
        Assert.NotNull(SilenceTrimmer.FindContent(TestClips.Constant(100, 0.001f), thresholdDb: -70));
        Assert.Null(SilenceTrimmer.FindContent(AudioClip.Silence(0)));
        Assert.Throws<ArgumentNullException>(() => SilenceTrimmer.FindContent(null!));
    }
}
