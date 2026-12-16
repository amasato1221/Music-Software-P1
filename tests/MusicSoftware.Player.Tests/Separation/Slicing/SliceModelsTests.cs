using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Slicing;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Slicing;

/// <summary>見つけ方の設定・種類の名前。</summary>
public sealed class SliceModelsTests
{
    [Theory]
    [InlineData(StemKind.Drums, 0.05, 1.5)]
    [InlineData(StemKind.Bass, 0.08, 2.0)]
    [InlineData(StemKind.Other, 0.15, 4.0)]
    [InlineData(StemKind.Vocals, 0.15, 4.0)]
    public void パートごとの既定値(StemKind kind, double gap, double length)
    {
        SliceDetectionOptions options = SliceDetectionOptions.DefaultFor(kind);
        Assert.Equal(0.5, options.Sensitivity);
        Assert.Equal(gap, options.MinGapSeconds);
        Assert.Equal(length, options.MaxLengthSeconds);
    }

    [Theory]
    // 範囲より下・範囲内・範囲より上
    [InlineData(-1, 0.001, 0.0, 0, 0.02, 0.05)]
    [InlineData(0.3, 0.1, 2.0, 0.3, 0.1, 2.0)]
    [InlineData(2, 5, 100, 1, 1.0, 30)]
    public void 範囲に収める(double s, double gap, double len, double es, double egap, double elen)
    {
        SliceDetectionOptions n = new SliceDetectionOptions(s, gap, len).Normalized();
        Assert.Equal(new SliceDetectionOptions(es, egap, elen), n);
    }

    [Theory]
    [InlineData(DrumNotes.Kick, "キック")]
    [InlineData(DrumNotes.Snare, "スネア")]
    [InlineData(DrumNotes.ClosedHiHat, "ハイハット閉")]
    [InlineData(DrumNotes.OpenHiHat, "ハイハット開")]
    [InlineData(DrumNotes.LowTom, "低いタム")]
    [InlineData(DrumNotes.HighTom, "高いタム")]
    [InlineData(DrumNotes.Crash, "クラッシュ")]
    [InlineData(DrumNotes.Ride, "ライド")]
    [InlineData(99, "ドラム")]
    public void ドラムの名前(int note, string expected) => Assert.Equal(expected, SliceLabels.Drum(note));

    [Theory]
    [InlineData(60, "C4")]
    [InlineData(45, "A2")]
    [InlineData(61, "C#4")]
    [InlineData(0, "C-1")]
    [InlineData(127, "G9")]
    [InlineData(-5, "C-1")]
    [InlineData(200, "G9")]
    public void 高さの名前(int note, string expected) => Assert.Equal(expected, SliceLabels.Pitch(note));
}
