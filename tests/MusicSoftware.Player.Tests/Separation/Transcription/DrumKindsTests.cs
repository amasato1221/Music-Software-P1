using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

/// <summary>タム・シンバル・開いたハイハットの見分け（1.6 で追加）。</summary>
public sealed class DrumKindsTests
{
    private static List<(double Seconds, int Note)> Hits(float[] audio) =>
        DrumTranscriber.Transcribe(audio, ExtraDrumSynth.SampleRate, CancellationToken.None).Select(h => (h.Seconds, h.Note)).ToList();

    private static void AssertHit(List<(double Seconds, int Note)> hits, double seconds, int note) =>
        Assert.Contains(hits, h => h.Note == note && Math.Abs(h.Seconds - seconds) < 0.015);

    [Fact]
    public void タムは帯の高い側か低い側かで高いタムと低いタムに分ける()
    {
        var audio = new float[ExtraDrumSynth.SampleRate * 2];
        ExtraDrumSynth.Tom(audio, 0.25, 160);
        ExtraDrumSynth.Tom(audio, 1.0, 300);
        var hits = Hits(audio);
        Assert.Equal(2, hits.Count);
        AssertHit(hits, 0.25, DrumNotes.LowTom);
        AssertHit(hits, 1.0, DrumNotes.HighTom);
    }

    [Fact]
    public void 減り方で_閉じたハイハット_開いたハイハット_シンバルに分け_シンバルは続けばライド()
    {
        var audio = new float[ExtraDrumSynth.SampleRate * 6];
        ExtraDrumSynth.HighNoise(audio, 0.25, 1, 2.0, 0.5f, 5);     // ぽつんと鳴るシンバル → クラッシュ
        ExtraDrumSynth.HighNoise(audio, 2.5, 8, 0.6, 0.3f, 6);      // 開いたハイハット
        ExtraDrumSynth.HighNoise(audio, 3.5, 1.5, 2.0, 0.2f, 10);   // 0.3 秒おきのシンバル → ライド
        ExtraDrumSynth.HighNoise(audio, 3.8, 1.5, 2.0, 0.2f, 11);
        var hits = Hits(audio);
        AssertHit(hits, 0.25, DrumNotes.Crash);
        AssertHit(hits, 2.5, DrumNotes.OpenHiHat);
        AssertHit(hits, 3.5, DrumNotes.Ride);
        AssertHit(hits, 3.8, DrumNotes.Ride);
    }

    [Fact]
    public void シンバルの残りの上の閉じたハイハットは閉じたハイハット()
    {
        var audio = new float[ExtraDrumSynth.SampleRate * 4];
        var random = new Random(2);
        ExtraDrumSynth.HighNoise(audio, 0.25, 1, 3.0, 0.3f, 20);
        for (int i = 0; i < 4; i++)
        {
            DrumSynth.HiHat(audio, 1.0 + i * 0.25, random, 0.5f);
        }

        var hits = Hits(audio);
        AssertHit(hits, 0.25, DrumNotes.Crash);
        for (int i = 0; i < 4; i++)
        {
            AssertHit(hits, 1.0 + i * 0.25, DrumNotes.ClosedHiHat);
        }
    }

    [Fact]
    public void キックのもれはタムにせず_タムのもれはキックにしない()
    {
        var audio = new float[ExtraDrumSynth.SampleRate * 2];
        DrumSynth.Kick(audio, 0.25);
        ExtraDrumSynth.Tom(audio, 1.0, 150);
        Assert.Equal([DrumNotes.Kick, DrumNotes.LowTom], Hits(audio).Select(h => h.Note));
    }

    [Fact]
    public void 減り方_測る間が短い_前の大きさに戻った_ふつう()
    {
        // 判定: 測る間が短い（真）／前の大きさまで戻った（真）／どちらも偽 → dB/秒
        float[] energy = [0, 0, 100, 50, 25, 12.5f, 6.25f, 3.125f];
        Assert.Equal(double.PositiveInfinity, DrumTranscriber.DecayRate(energy, 2, 5, 0.1));        // 3 フレーム < 4
        float[] floor = [10, 10, 100, 50, 25, 12, 11, 10];
        Assert.Equal(double.PositiveInfinity, DrumTranscriber.DecayRate(floor, 2, 7, 0.1));          // 前の 10 の 1.2 倍以内に戻った
        // 100 → 3.125（-15.05 dB）を 0.5 秒で → 約 30.1 dB/秒
        Assert.Equal(30.1, DrumTranscriber.DecayRate(energy, 2, 7, 0.1), 1);
        // 頭の近く（前のフレームがない）は前の大きさ 0 とみなす
        Assert.Equal(30.1, DrumTranscriber.DecayRate([100, 50, 25, 12.5f, 6.25f, 3.125f], 0, 5, 0.1), 1);
    }

    [Fact]
    public void シンバルの見分け_前_後ろ_どちらも近くにない()
    {
        // 判定: 前が近い（真・偽）× 後ろが近い（真・偽）
        var hits = DrumTranscriber.ClassifyCymbals([(0.0, 1), (0.5, 1), (2.0, 1), (4.0, 1), (4.4, 1)]).Select(h => h.Note).ToList();
        Assert.Equal([DrumNotes.Ride, DrumNotes.Ride, DrumNotes.Crash, DrumNotes.Ride, DrumNotes.Ride], hits);
        Assert.Empty(DrumTranscriber.ClassifyCymbals([]));
    }
}
