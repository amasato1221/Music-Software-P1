using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Notation;

/// <summary>五線の種類（音部記号）。</summary>
public enum StaffKind
{
    /// <summary>ト音記号</summary>
    Treble,

    /// <summary>ト音記号（1オクターブ下げて読む）</summary>
    Treble8vb,

    /// <summary>ヘ音記号</summary>
    Bass,
}

/// <summary>音符の前に書く臨時記号。</summary>
public enum Accidental
{
    /// <summary>書かない</summary>
    None,

    /// <summary>♯</summary>
    Sharp,

    /// <summary>♭</summary>
    Flat,

    /// <summary>♮</summary>
    Natural,
}

/// <summary>譜面の表示のしかた。</summary>
public enum ScoreView
{
    /// <summary>五線譜だけ</summary>
    Score,

    /// <summary>TAB譜だけ</summary>
    Tab,

    /// <summary>五線譜とTAB譜</summary>
    ScoreAndTab,
}

/// <summary>符頭1つ。</summary>
public sealed class ScoreHead
{
    /// <summary>元のノート</summary>
    public required NoteEvent Source { get; init; }

    /// <summary>音名（書く高さ。Treble8vb では実音より1オクターブ上）</summary>
    public SpelledPitch Pitch { get; init; }

    /// <summary>五線の位置（0＝第1線、1＝第1間、…8＝第5線。半段ずつ）</summary>
    public int Position { get; init; }

    /// <summary>臨時記号</summary>
    public Accidental Accidental { get; set; }

    /// <summary>前の音符からタイでつながっているか</summary>
    public bool TiedFromPrevious { get; init; }
}

/// <summary>音符（和音を含む）または休符1つ。</summary>
public sealed class ScoreElement
{
    /// <summary>開始位置（ティック）</summary>
    public long StartTick { get; init; }

    /// <summary>長さ</summary>
    public required NoteDuration Duration { get; init; }

    /// <summary>休符か</summary>
    public bool IsRest => Heads.Count == 0;

    /// <summary>1小節まるごとの休符か</summary>
    public bool IsMeasureRest { get; init; }

    /// <summary>符頭（低い順。休符なら空）</summary>
    public IReadOnlyList<ScoreHead> Heads { get; init; } = Array.Empty<ScoreHead>();

    /// <summary>次の音符へタイでつなぐか</summary>
    public bool TieToNext { get; init; }

    /// <summary>符幹を上に向けるか</summary>
    public bool StemUp { get; init; }
}

/// <summary>TAB譜の数字1つ。</summary>
/// <param name="Source">元のノート</param>
/// <param name="StartTick">表示する位置（グリッドに揃えた開始位置）</param>
/// <param name="Position">弦とフレット（弾けない音は null）</param>
public sealed record TabNote(NoteEvent Source, long StartTick, FretPosition? Position);

/// <summary>1小節分の譜面。</summary>
public sealed class ScoreMeasure
{
    /// <summary>小節の番号（0から）</summary>
    public int Index { get; init; }

    /// <summary>開始（ティック）</summary>
    public long StartTick { get; init; }

    /// <summary>終わり（ティック）</summary>
    public long EndTick { get; init; }

    /// <summary>この小節の拍子の分子（Issue #164 で拍子が途中で変わるようになった）</summary>
    public int Numerator { get; init; } = 4;

    /// <summary>この小節の拍子の分母</summary>
    public int Denominator { get; init; } = 4;

    /// <summary>前の小節と拍子が違い、小節の頭に拍子記号を書くか（最初の小節は段の頭に書くので false）</summary>
    public bool ShowsTimeSignature { get; init; }

    /// <summary>五線ごとの音符・休符（<see cref="ScoreDocument.Staves"/> と同じ順）</summary>
    public required IReadOnlyList<IReadOnlyList<ScoreElement>> Staves { get; init; }

    /// <summary>TAB譜の数字</summary>
    public IReadOnlyList<TabNote> TabNotes { get; init; } = Array.Empty<TabNote>();

    /// <summary>コードダイアグラム</summary>
    public IReadOnlyList<ChordDiagramMark> Diagrams { get; init; } = Array.Empty<ChordDiagramMark>();

    /// <summary>何かが始まる位置（ティック、昇順）。五線どうし・TABの縦をそろえるための列</summary>
    public IReadOnlyList<long> Columns { get; init; } = Array.Empty<long>();
}

/// <summary>1トラック分の譜面。</summary>
public sealed class ScoreDocument
{
    /// <summary>調号（＋はシャープ、－はフラットの数）</summary>
    public int Fifths { get; init; }

    /// <summary>曲の最初の拍子の分子（途中の変化は <see cref="ScoreMeasure.Numerator"/>）</summary>
    public int Numerator { get; init; } = 4;

    /// <summary>曲の最初の拍子の分母</summary>
    public int Denominator { get; init; } = 4;

    /// <summary>五線（上から順）</summary>
    public IReadOnlyList<StaffKind> Staves { get; init; } = Array.Empty<StaffKind>();

    /// <summary>小節</summary>
    public IReadOnlyList<ScoreMeasure> Measures { get; init; } = Array.Empty<ScoreMeasure>();

    /// <summary>TAB譜の開放弦（1弦から順）</summary>
    public IReadOnlyList<int> Tuning { get; init; } = Array.Empty<int>();

    /// <summary>表示用に揃えたグリッド（ティック）</summary>
    public int GridTicks { get; init; }
}
