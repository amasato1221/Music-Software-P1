using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>ボーカルの扱い（自動判定・あり・なし）と、ボーカルを「その他」にまとめる書き込み口のテスト。</summary>
public class VocalMergeSinkTests
{
    /// <summary>区間1つ分（ドラム→ベース→その他→ボーカルの順）を書く。値はパート番号＋1 を基準にした列。</summary>
    private static void WriteSegment(IStemSink sink, int frames, float vocalGain = 4f)
    {
        for (int s = 0; s < 4; s++)
        {
            float gain = s == 3 ? vocalGain : s + 1;
            float[] left = Enumerable.Range(0, frames).Select(i => (i + 1) * gain).ToArray();
            float[] right = left.Select(v => -v).ToArray();
            sink.Write(s, left, right);
        }
    }

    // ───────────── 名前と判定 ─────────────

    [Fact]
    public void 選択肢は自動判定あり_なしの順で名前がある()
    {
        Assert.Equal(new[] { StemVocalMode.Auto, StemVocalMode.Present, StemVocalMode.Absent }, StemVocalModes.All);
        Assert.Equal("自動判定", StemVocalModes.DisplayName(StemVocalMode.Auto));
        Assert.Equal("あり", StemVocalModes.DisplayName(StemVocalMode.Present));
        Assert.Equal("なし（インスト曲）", StemVocalModes.DisplayName(StemVocalMode.Absent));
        Assert.Throws<ArgumentOutOfRangeException>(() => StemVocalModes.DisplayName((StemVocalMode)99));
    }

    /// <summary>
    /// 複数条件網羅：C1「全体が 0 以下」× C2「ボーカル ＜ 全体×基準」の4通り（判定は C1 || C2）。
    /// </summary>
    [Theory]
    [InlineData(-1.0, -1.0, true)]    // C1 真・C2 真（-1 ＜ -0.01）
    [InlineData(0.0, 0.0, true)]      // C1 真・C2 偽（0 ＜ 0 は偽）＝無音の曲
    [InlineData(100.0, 0.99, true)]   // C1 偽・C2 真（基準 1.0 より小さい）
    [InlineData(100.0, 1.0, false)]   // C1 偽・C2 偽（ちょうど基準＝なしとはみなさない）
    public void 自動判定はボーカルが全体の1パーセント未満か無音ならなし(double total, double vocal, bool expected)
    {
        Assert.Equal(expected, StemVocalModes.IsVocalAbsent(vocal, total));
    }

    [Fact]
    public void 書き込み先の数とまとめる番号()
    {
        Assert.Equal(4, VocalMergeSink.OutputCount(StemVocalMode.Present));
        Assert.Equal(3, VocalMergeSink.OutputCount(StemVocalMode.Absent));
        Assert.Equal(5, VocalMergeSink.OutputCount(StemVocalMode.Auto));
        Assert.Equal(-1, VocalMergeSink.MergedIndex(StemVocalMode.Present));
        Assert.Equal(2, VocalMergeSink.MergedIndex(StemVocalMode.Absent));
        Assert.Equal(4, VocalMergeSink.MergedIndex(StemVocalMode.Auto));
        Assert.Throws<ArgumentOutOfRangeException>(() => VocalMergeSink.OutputCount((StemVocalMode)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => VocalMergeSink.MergedIndex((StemVocalMode)99));
    }

    [Fact]
    public void 引数の誤り()
    {
        Assert.Throws<ArgumentNullException>(() => new VocalMergeSink(null!, StemVocalMode.Auto));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VocalMergeSink(new RecordingSink(), (StemVocalMode)99));
    }

    // ───────────── 振り分け ─────────────

    [Fact]
    public void ありはそのまま4つに書き音の強さを数える()
    {
        var inner = new RecordingSink();
        var sink = new VocalMergeSink(inner, StemVocalMode.Present);

        WriteSegment(sink, 2);

        Assert.Equal(new[] { 0, 1, 2, 3 }, inner.Stems.Keys.Order());
        Assert.Equal(new[] { 4f, 8f }, inner.Stems[3].Left);
        Assert.Equal(new[] { -3f, -6f }, inner.Stems[2].Right);
        // 1フレーム目と2フレーム目（左右）の2乗和：パート s は (s+1)^2 × (1+4) × 2
        Assert.Equal(16 * 5 * 2, sink.VocalEnergy, 6);
        Assert.Equal((1 + 4 + 9 + 16) * 5 * 2, sink.TotalEnergy, 6);
    }

    [Fact]
    public void なしはその他にボーカルを足して3つに書く()
    {
        var inner = new RecordingSink();
        var sink = new VocalMergeSink(inner, StemVocalMode.Absent);

        WriteSegment(sink, 2);

        Assert.Equal(new[] { 0, 1, 2 }, inner.Stems.Keys.Order());
        Assert.Equal(new[] { 1f, 2f }, inner.Stems[0].Left);
        Assert.Equal(new[] { 2f, 4f }, inner.Stems[1].Left);
        Assert.Equal(new[] { 7f, 14f }, inner.Stems[2].Left);     // 3 + 4
        Assert.Equal(new[] { -7f, -14f }, inner.Stems[2].Right);
        Assert.Equal(16 * 5 * 2, sink.VocalEnergy, 6);
    }

    [Fact]
    public void 自動は4つに書きまとめた分を5つ目に書く()
    {
        var inner = new RecordingSink();
        var sink = new VocalMergeSink(inner, StemVocalMode.Auto);

        WriteSegment(sink, 2);
        WriteSegment(sink, 3);   // 2回目は長い区間（たくわえる場所を大きくする）
        WriteSegment(sink, 1);   // 3回目は短い区間（たくわえる場所はそのまま）

        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, inner.Stems.Keys.Order());
        Assert.Equal(new[] { 3f, 6f, 3f, 6f, 9f, 3f }, inner.Stems[2].Left);
        Assert.Equal(new[] { 4f, 8f, 4f, 8f, 12f, 4f }, inner.Stems[3].Left);
        Assert.Equal(new[] { 7f, 14f, 7f, 14f, 21f, 7f }, inner.Stems[4].Left);
        Assert.Equal(new[] { -7f, -14f, -7f, -14f, -21f, -7f }, inner.Stems[4].Right);
    }

    [Fact]
    public void その他より先にボーカルが来たら例外()
    {
        var sink = new VocalMergeSink(new RecordingSink(), StemVocalMode.Absent);
        Assert.Throws<InvalidOperationException>(() => sink.Write(3, new float[2], new float[2]));
    }

    [Fact]
    public void その他とボーカルの長さが違えば例外()
    {
        var sink = new VocalMergeSink(new RecordingSink(), StemVocalMode.Auto);
        sink.Write(2, new float[2], new float[2]);
        Assert.Throws<InvalidOperationException>(() => sink.Write(3, new float[3], new float[3]));
    }

    [Fact]
    public void その他1つにボーカル2つは例外()
    {
        var sink = new VocalMergeSink(new RecordingSink(), StemVocalMode.Absent);
        sink.Write(2, new float[2], new float[2]);
        sink.Write(3, new float[2], new float[2]);
        Assert.Throws<InvalidOperationException>(() => sink.Write(3, new float[2], new float[2]));
    }
}
