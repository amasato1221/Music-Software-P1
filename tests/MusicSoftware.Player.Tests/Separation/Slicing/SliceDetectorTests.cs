using MusicSoftware.Player.Separation.Slicing;
using MusicSoftware.Player.Tests.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Slicing;

/// <summary>1音ずつの候補の見つけ方。</summary>
public sealed class SliceDetectorTests
{
    private const int Rate = SliceTone.SampleRate;
    private static readonly SliceDetectionOptions Bass = new(0.5, 0.08, 2.0);

    [Fact]
    public void ベースの音を1音ずつ見つけ高さを付ける()
    {
        float[] audio = SliceTone.Silence(2.0);
        SliceTone.Note(audio, 0.2, 110, 0.45);
        SliceTone.Note(audio, 0.7, 146.83, 0.45);
        SliceTone.Note(audio, 1.2, 110, 0.45);

        IReadOnlyList<SliceCandidate> found = SliceDetector.Detect(audio, Rate, false, Bass, CancellationToken.None);

        Assert.Equal(["A2", "D3", "A2"], found.Select(c => c.Label));
        Assert.Equal(["pitch:45", "pitch:50", "pitch:45"], found.Select(c => c.GroupKey));
        for (int i = 0; i < 3; i++)
        {
            double expected = 0.2 + i * 0.5;
            Assert.InRange(found[i].StartSeconds, expected - 0.03, expected + 0.01);
            // 次の音の手前で終わる
            Assert.True(found[i].EndSeconds <= expected + 0.5);
            Assert.True(found[i].EndSeconds - found[i].StartSeconds > 0.3);
        }

        Assert.All(found, c => Assert.InRange(c.Strength, 0.5, 1.0));
    }

    [Fact]
    public void 似た音をまとめると高さごとに強いものが残る()
    {
        var candidates = new[]
        {
            new SliceCandidate(0.0, 0.4, "A2", "pitch:45", 0.5),
            new SliceCandidate(0.5, 0.9, "D3", "pitch:50", 0.8),
            new SliceCandidate(1.0, 1.4, "A2", "pitch:45", 0.9),
            new SliceCandidate(1.5, 1.9, "A2", "pitch:45", 0.9),
        };

        IReadOnlyList<SliceCandidate> picked = SliceDetector.Representatives(candidates);

        // A2 は強さ 0.9 が2つあるので早い方。並びは開始の早い順
        Assert.Equal([candidates[1], candidates[2]], picked);
    }

    [Fact]
    public void 高さのない音は音という名前になる()
    {
        float[] audio = SliceTone.Silence(1.0);
        SliceTone.Noise(audio, 0.2, 0.4, 0.5f);

        SliceCandidate c = Assert.Single(SliceDetector.Detect(audio, Rate, false, Bass, CancellationToken.None));
        Assert.Equal(SliceLabels.Unpitched, c.Label);
        Assert.Equal("pitch:none", c.GroupKey);
    }

    [Fact]
    public void 最大の長さで切る()
    {
        float[] audio = SliceTone.Silence(2.0);
        SliceTone.Note(audio, 0.2, 110, 1.5, decay: 0.5);

        SliceCandidate c = Assert.Single(SliceDetector.Detect(audio, Rate, false, Bass with { MaxLengthSeconds = 0.3 }, CancellationToken.None));
        Assert.Equal(0.3, c.EndSeconds - c.StartSeconds, 3);
    }

    [Fact]
    public void 無音や短すぎる音は候補にしない()
    {
        Assert.Empty(SliceDetector.Detect(SliceTone.Silence(1.0), Rate, false, Bass, CancellationToken.None));

        float[] audio = SliceTone.Silence(2.0);
        SliceTone.Note(audio, 0.2, 110, 0.5);
        // 5ms だけの強い雑音（始まりとしては見つかるが、短すぎる）
        var random = new Random(5);
        for (int i = 0; i < 0.005 * Rate; i++)
        {
            audio[(int)(1.2 * Rate) + i] = (float)(random.NextDouble() * 2 - 1);
        }

        SliceCandidate c = Assert.Single(SliceDetector.Detect(audio, Rate, false, Bass with { Sensitivity = 1 }, CancellationToken.None));
        Assert.Equal("A2", c.Label);
    }

    [Fact]
    public void ドラムは種類を付け_同時に鳴る音は強い方の名前で1つにする()
    {
        (float[] audio, _) = DrumSynth.EightBeat(bars: 1);

        IReadOnlyList<SliceCandidate> found = SliceDetector.Detect(audio, Rate, true, new SliceDetectionOptions(0.5, 0.05, 1.5), CancellationToken.None);

        // 拍の頭（キック・スネアとハイハットが同時）と裏（ハイハットだけ）で 8 個
        Assert.Equal(8, found.Count);
        Assert.Equal("キック", found[0].Label);
        Assert.Equal("drum:36", found[0].GroupKey);
        Assert.Equal("ハイハット閉", found[1].Label);
        // 拍の頭はハイハットの方が強くても、胴の音（キック・スネア）の名前にする
        Assert.Equal("スネア", found[2].Label);
        Assert.Equal(3, SliceDetector.Representatives(found).Count);
    }

    [Fact]
    public void ドラムは感度が低いと弱い音を捨てる()
    {
        (float[] audio, _) = DrumSynth.EightBeat(bars: 1);
        var low = new SliceDetectionOptions(0, 0.05, 1.5);
        var high = new SliceDetectionOptions(1, 0.05, 1.5);

        int lowCount = SliceDetector.Detect(audio, Rate, true, low, CancellationToken.None).Count;
        int highCount = SliceDetector.Detect(audio, Rate, true, high, CancellationToken.None).Count;

        Assert.True(lowCount < highCount, $"{lowCount} < {highCount}");
    }

    [Fact]
    public void 終わりは音が小さくなったところ()
    {
        float[] audio = SliceTone.Silence(1.0);
        SliceTone.Note(audio, 0.1, 220, 0.2, decay: 0);

        (double end, float peak) = SliceDetector.TrimTail(audio, Rate, 0.1, 0.9);
        Assert.InRange(end, 0.29, 0.31);
        Assert.True(peak > 0.5f);

        Assert.Equal((0.5, 0f), SliceDetector.TrimTail(audio, Rate, 0.5, 0.9));
    }

    [Fact]
    public void 中止できる_引数を確かめる()
    {
        float[] audio = SliceTone.Silence(1.0);
        SliceTone.Note(audio, 0.2, 110, 0.4);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => SliceDetector.Detect(audio, Rate, false, Bass, cancel.Token));
        Assert.Throws<ArgumentNullException>(() => SliceDetector.Detect(audio, Rate, false, null!, CancellationToken.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => SliceDetector.Detect(audio, 0, false, Bass, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => SliceDetector.Representatives(null!));
    }

    [Theory]
    // 後の音: 優先度, 強さ → 残る名前（前の音は優先度 0・強さ 0.5 の「前」）
    // 優先度が高い（小さい）→ 後の名前
    [InlineData(-1, 0.1, "後")]
    // 同じ優先度で強い → 後の名前
    [InlineData(0, 0.9, "後")]
    // 同じ優先度で弱い → 前の名前
    [InlineData(0, 0.1, "前")]
    // 優先度が低い（大きい）→ 強くても前の名前
    [InlineData(1, 0.9, "前")]
    public void 近すぎる始まりは1つにまとめる(int priority, double strength, string expected)
    {
        var onsets = new[]
        {
            new SliceDetector.Onset(1.00, "前", "a", 0.5, 0),
            new SliceDetector.Onset(1.02, "後", "b", strength, priority),
            new SliceDetector.Onset(2.00, "次", "c", 0.5, 0),
        };

        List<SliceDetector.Onset> kept = SliceDetector.Thin(onsets, 0.05);

        Assert.Equal(2, kept.Count);
        Assert.Equal(1.00, kept[0].Seconds);
        Assert.Equal(expected, kept[0].Label);
        Assert.Equal("次", kept[1].Label);
    }

    [Theory]
    [InlineData(36, false)]
    [InlineData(38, false)]
    [InlineData(45, false)]
    [InlineData(48, false)]
    [InlineData(42, true)]
    [InlineData(46, true)]
    [InlineData(49, true)]
    [InlineData(51, true)]
    public void ハイハットとシンバルは金物(int note, bool expected) => Assert.Equal(expected, SliceDetector.IsMetal(note));
}
