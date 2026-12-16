using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.IO;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// MusicXmlHarmony（コード名と &lt;harmony&gt; の変換）のテスト（U-MX-01〜）。
/// 条件の組み合わせは docs/tests/シーケンサー_テスト仕様書.md 3.27 の MCC 表。
/// </summary>
public class MusicXmlHarmonyTests
{
    [Fact]
    public void U_MX_01_読めないコード名はnull()
    {
        Assert.Null(MusicXmlHarmony.ToParts("Xyz", false));
        Assert.Null(MusicXmlHarmony.ToParts(null, false));
    }

    [Fact]
    public void U_MX_02_すべての種類がkindに変わり_名前に戻る()
    {
        foreach (ChordType type in ChordTypes.All)
        {
            string name = "C" + type.Symbol;
            HarmonyParts parts = MusicXmlHarmony.ToParts(name, false)!;
            Assert.False(string.IsNullOrEmpty(parts.Kind));

            // text 属性あり・なし（kind と追加音だけ）のどちらでも元の名前に戻る
            Assert.Equal(name, MusicXmlHarmony.ToName(parts.RootStep, parts.RootAlter, parts.Kind, parts.KindText, parts.AddDegree, null, 0));
            Assert.Equal(name, MusicXmlHarmony.ToName(parts.RootStep, parts.RootAlter, parts.Kind, null, parts.AddDegree, null, 0));
        }
    }

    [Theory]
    [InlineData("F#m7", false, "F", 1, null, 0)]      // ♯ 系
    [InlineData("Bb7", true, "B", -1, null, 0)]       // ♭ 系
    [InlineData("C/E", false, "C", 0, "E", 0)]        // 分数コード
    [InlineData("A#/C#", true, "B", -1, "D", -1)]     // ♭ 系の分数コード（ベースも ♭）
    public void U_MX_03_ルートとベースの音名(string chord, bool flats, string root, int rootAlter, string? bass, int bassAlter)
    {
        HarmonyParts parts = MusicXmlHarmony.ToParts(chord, flats)!;
        Assert.Equal(root, parts.RootStep);
        Assert.Equal(rootAlter, parts.RootAlter);
        Assert.Equal(bass, parts.BassStep);
        Assert.Equal(bassAlter, parts.BassAlter);
    }

    [Fact]
    public void U_MX_04_追加音のある種類()
    {
        Assert.Equal(("suspended-fourth", (int?)7), Kind("C7sus4"));
        Assert.Equal(("major", (int?)9), Kind("Cadd9"));
        Assert.Equal(("minor", (int?)9), Kind("Cmadd9"));
        Assert.Equal(("major", (int?)null), Kind("C"));

        static (string, int?) Kind(string name)
        {
            HarmonyParts p = MusicXmlHarmony.ToParts(name, false)!;
            return (p.Kind, p.AddDegree);
        }
    }

    [Theory]
    [InlineData("Z", 0, "major", null, null, null, 0, null)]                 // ルートが読めない
    [InlineData("A", 0, "minor-seventh", "m7", null, null, 0, "Am7")]        // text で読める
    [InlineData("A", 0, "minor-seventh", "", null, null, 0, "Am7")]          // text が空 → kind で読む
    [InlineData("A", 0, "minor-seventh", "謎", null, null, 0, "Am7")]        // text が読めない → kind で読む
    [InlineData("D", 0, "major", null, 7, null, 0, "D")]                     // 追加音が合わない → kind だけで合わせる
    [InlineData("D", 0, "suspended-fourth", null, 7, null, 0, "D7sus4")]     // kind と追加音が合う
    [InlineData("D", 0, "neapolitan", null, null, null, 0, null)]            // 知らない kind
    [InlineData("D", 0, null, null, null, null, 0, null)]                    // kind がない
    [InlineData("e", -1, "major", null, null, "g", 0, "D#/G")]               // 小文字の幹音・ベースあり
    [InlineData("C", 0, "major", null, null, "Q", 0, "C")]                   // 読めないベースは付けない
    [InlineData("B", 1, "major", null, null, null, 0, "C")]                  // B# は C
    public void U_MX_05_harmonyからコード名(string root, int alter, string? kind, string? text, int? add, string? bass, int bassAlter, string? expected) =>
        Assert.Equal(expected, MusicXmlHarmony.ToName(root, alter, kind, text, add, bass, bassAlter));
}
