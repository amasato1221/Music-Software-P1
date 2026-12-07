using System.Diagnostics.CodeAnalysis;

namespace MusicSoftware.Audio.Music;

/// <summary>
/// コード（和音）。ルートの音名・種類・ベース音（分数コードのとき）で表す。
/// 例：Am7 → Root=9, Type=m7。C/E → Root=0, Type=メジャー, Bass=4。
/// </summary>
public sealed record ChordSymbol
{
    private static readonly string[] SharpNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    private static readonly string[] FlatNames = { "C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B" };

    /// <summary>作成する。音名は 12 で割った余り（0=C … 11=B）に直す。ベースがルートと同じなら分数コードにしない。</summary>
    /// <param name="root">ルートの音名（0=C … 11=B。範囲外は 12 で割った余り）</param>
    /// <param name="type">種類</param>
    /// <param name="bass">ベース音の音名（分数コードでなければ null）</param>
    public ChordSymbol(int root, ChordType type, int? bass = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        Root = Mod12(root);
        Type = type;
        Bass = bass is int b && Mod12(b) != Root ? Mod12(b) : null;
    }

    /// <summary>ルートの音名（0=C … 11=B）</summary>
    public int Root { get; }

    /// <summary>種類</summary>
    public ChordType Type { get; }

    /// <summary>ベース音の音名（分数コードでなければ null）</summary>
    public int? Bass { get; }

    /// <summary>コード名（# で表記。例 "C#m7"、"C/E"）</summary>
    public string Name => GetName(useFlats: false);

    /// <summary>構成音の音名（0～11、ルートから順。ベース音は含まない）</summary>
    public IReadOnlyList<int> PitchClasses => Type.Intervals.Select(i => Mod12(Root + i)).ToArray();

    /// <summary>コード名を作る。</summary>
    /// <param name="useFlats">true なら ♭ 系（Bb、Eb など）で書く</param>
    public string GetName(bool useFlats)
    {
        string[] names = useFlats ? FlatNames : SharpNames;
        string name = names[Root] + Type.Symbol;
        return Bass is int b ? name + "/" + names[b] : name;
    }

    /// <summary>
    /// 構成音のノート番号を低い順に返す。ルートを rootNote に置き、分数コードならベース音をその下に置く。
    /// 0～127 の範囲外になる音は除く。
    /// </summary>
    /// <param name="rootNote">ルートのノート番号（例 60 = C4）</param>
    public IReadOnlyList<int> GetNotes(int rootNote)
    {
        var notes = new List<int>();
        if (Bass is int b)
        {
            // ルートより下で最も近いベース音（ベースはルートと違う音名なので、1～11 半音下）
            notes.Add(rootNote - Mod12(Root - b));
        }

        notes.AddRange(Type.Intervals.Select(i => rootNote + i));
        return notes.Where(NoteUtil.IsValid).ToArray();
    }

    /// <summary>コード名を読み取る。読めなければ false。</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out ChordSymbol? chord) =>
        (chord = ChordParser.Parse(text)) is not null;

    /// <summary>コード名を読み取る。読めなければ <see cref="FormatException"/>。</summary>
    public static ChordSymbol Parse(string? text) =>
        ChordParser.Parse(text) ?? throw new FormatException($"コード名「{text}」を読み取れません。");

    /// <inheritdoc />
    public override string ToString() => Name;

    internal static int Mod12(int value) => ((value % 12) + 12) % 12;
}
