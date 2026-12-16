using MusicSoftware.Audio.Music;

namespace MusicSoftware.Sequencer.IO;

/// <summary>
/// コード名と MusicXML の &lt;harmony&gt;（ルート・種類 kind・追加音 degree・ベース）の変換。
/// </summary>
public static class MusicXmlHarmony
{
    private static readonly string[] Letters = { "C", "D", "E", "F", "G", "A", "B" };

    /// <summary>コードの種類（記号）と MusicXML の kind・追加音の対応。</summary>
    private static readonly (string Symbol, string Kind, int? AddDegree)[] Kinds =
    {
        (string.Empty, "major", null),
        ("m", "minor", null),
        ("7", "dominant", null),
        ("M7", "major-seventh", null),
        ("m7", "minor-seventh", null),
        ("mM7", "major-minor", null),
        ("6", "major-sixth", null),
        ("m6", "minor-sixth", null),
        ("dim", "diminished", null),
        ("dim7", "diminished-seventh", null),
        ("m7-5", "half-diminished", null),
        ("aug", "augmented", null),
        ("aug7", "augmented-seventh", null),
        ("sus2", "suspended-second", null),
        ("sus4", "suspended-fourth", null),
        ("7sus4", "suspended-fourth", 7),
        ("add9", "major", 9),
        ("madd9", "minor", 9),
        ("9", "dominant-ninth", null),
        ("M9", "major-ninth", null),
        ("m9", "minor-ninth", null),
        ("5", "power", null),
    };

    /// <summary>
    /// コード名を &lt;harmony&gt; の中身に変える。読めないコード名なら null。
    /// </summary>
    /// <param name="chordName">コード名（例 "Am7"、"C/E"）</param>
    /// <param name="useFlats">♭ 系で音名を書くか（調号がフラットのとき true）</param>
    public static HarmonyParts? ToParts(string? chordName, bool useFlats)
    {
        if (!ChordSymbol.TryParse(chordName, out ChordSymbol? chord))
        {
            return null;
        }

        (string _, string kind, int? add) = Kinds.First(k => k.Symbol == chord.Type.Symbol);
        (string rootStep, int rootAlter) = Spell(chord.Root, useFlats);
        (string Step, int Alter)? bass = chord.Bass is int b ? Spell(b, useFlats) : null;
        return new HarmonyParts(rootStep, rootAlter, kind, chord.Type.Symbol, add, bass?.Step, bass?.Alter ?? 0);
    }

    /// <summary>
    /// &lt;harmony&gt; の中身からコード名を作る（♯ 系の名前。例 "A#m7"）。
    /// kind の text 属性で読めればそれを優先し、だめなら kind と追加音から決める。どちらでも読めなければ null。
    /// </summary>
    /// <param name="rootStep">ルートの幹音（"C"～"B"）</param>
    /// <param name="rootAlter">ルートの変化（♯=+1、♭=-1）</param>
    /// <param name="kind">kind の値（例 "minor-seventh"）</param>
    /// <param name="kindText">kind の text 属性（ないなら null）</param>
    /// <param name="addDegree">degree で足した音（7 か 9。なければ null）</param>
    /// <param name="bassStep">ベースの幹音（分数コードでなければ null）</param>
    /// <param name="bassAlter">ベースの変化</param>
    public static string? ToName(string rootStep, int rootAlter, string? kind, string? kindText, int? addDegree, string? bassStep, int bassAlter)
    {
        int? root = PitchOf(rootStep, rootAlter);
        if (root is null)
        {
            return null;
        }

        int? bass = bassStep is null ? null : PitchOf(bassStep, bassAlter);
        ChordType? type = null;
        if (!string.IsNullOrWhiteSpace(kindText) && ChordTypes.FindBySymbol(kindText.Trim()) is { } byText)
        {
            type = byText;
        }
        else
        {
            // 追加音まで合うものを先に、なければ kind だけ合うもの
            string k = (kind ?? string.Empty).Trim();
            int index = Array.FindIndex(Kinds, x => x.Kind == k && x.AddDegree == addDegree);
            if (index < 0)
            {
                index = Array.FindIndex(Kinds, x => x.Kind == k);
            }

            if (index >= 0)
            {
                type = ChordTypes.FindBySymbol(Kinds[index].Symbol);
            }
        }

        return type is null ? null : new ChordSymbol(root.Value, type, bass).Name;
    }

    /// <summary>音名（0～11）を幹音と変化に分ける。</summary>
    internal static (string Step, int Alter) Spell(int pitchClass, bool useFlats)
    {
        string name = new ChordSymbol(pitchClass, ChordTypes.Major).GetName(useFlats);
        int alter = name.Length > 1 ? (name[1] == '#' ? 1 : -1) : 0;
        return (name[..1], alter);
    }

    /// <summary>幹音と変化から音名（0～11）を求める。幹音が C～B でなければ null。</summary>
    internal static int? PitchOf(string step, int alter)
    {
        int index = Array.IndexOf(Letters, step.Trim().ToUpperInvariant());
        if (index < 0)
        {
            return null;
        }

        int natural = Notation.KeySignature.NaturalPitch(index);
        return (((natural + alter) % 12) + 12) % 12;
    }
}

/// <summary>&lt;harmony&gt; に書く中身。</summary>
/// <param name="RootStep">ルートの幹音</param>
/// <param name="RootAlter">ルートの変化</param>
/// <param name="Kind">kind の値</param>
/// <param name="KindText">kind の text 属性（画面で見せる記号）</param>
/// <param name="AddDegree">degree で足す音（なければ null）</param>
/// <param name="BassStep">ベースの幹音（分数コードでなければ null）</param>
/// <param name="BassAlter">ベースの変化</param>
public sealed record HarmonyParts(string RootStep, int RootAlter, string Kind, string KindText, int? AddDegree, string? BassStep, int BassAlter);
