using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Harmony;

/// <summary>コード進行の1つ（休みなら Chord は null）。</summary>
/// <param name="Chord">コード（休みは null）</param>
/// <param name="StartTick">開始（進行の始めからのティック）</param>
/// <param name="LengthTicks">長さ</param>
public sealed record ProgressionItem(ChordSymbol? Chord, long StartTick, long LengthTicks);

/// <summary>コード進行の解析結果。</summary>
/// <param name="Items">コード（位置順）</param>
/// <param name="Errors">読めなかった書き方</param>
/// <param name="TotalTicks">全体の長さ</param>
public sealed record ProgressionParseResult(IReadOnlyList<ProgressionItem> Items, IReadOnlyList<string> Errors, long TotalTicks)
{
    /// <summary>エラーがなく、コードが1つ以上あるか</summary>
    public bool IsValid => Errors.Count == 0 && Items.Any(i => i.Chord is not null);
}

/// <summary>
/// コード進行の文字列（例 <c>C | Am | F G7</c>）を読み、ノートにする。
/// <list type="bullet">
/// <item><c>|</c> が小節の区切り。1小節に複数書くと等分する（割り切れない分は最後のコードに足す）</item>
/// <item><c>-</c> または <c>N.C.</c> は休み、<c>%</c> は直前のコードをもう一度</item>
/// <item>中身のない小節（<c>| |</c>）は1小節休み。先頭と末尾の <c>|</c> は無視する</item>
/// </list>
/// </summary>
public static class ChordProgression
{
    /// <summary>コード進行で置くルートの基準（C3。ルートは C3～B3 に置く）</summary>
    public const int BaseRootNote = 48;

    /// <summary>コード進行で置くノートの強さ</summary>
    public const int DefaultVelocity = 100;

    /// <summary>解析する。</summary>
    /// <param name="text">コード進行</param>
    /// <param name="ticksPerBar">1小節のティック数</param>
    public static ProgressionParseResult Parse(string? text, long ticksPerBar)
    {
        if (ticksPerBar <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ticksPerBar));
        }

        var items = new List<ProgressionItem>();
        var errors = new List<string>();
        List<string> bars = (text ?? string.Empty).Split('|').Select(b => b.Trim()).ToList();

        // 先頭と末尾の「|」でできる空の小節は数えない
        if (bars.Count > 1 && bars[0].Length == 0)
        {
            bars.RemoveAt(0);
        }

        if (bars.Count > 1 && bars[^1].Length == 0)
        {
            bars.RemoveAt(bars.Count - 1);
        }

        ChordSymbol? previous = null;
        long barStart = 0;
        foreach (string bar in bars)
        {
            string[] tokens = bar.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                if (bars.Count > 1)
                {
                    items.Add(new ProgressionItem(null, barStart, ticksPerBar));
                    barStart += ticksPerBar;
                }

                continue;
            }

            long each = ticksPerBar / tokens.Length;
            for (int i = 0; i < tokens.Length; i++)
            {
                long start = barStart + (each * i);
                long length = i == tokens.Length - 1 ? ticksPerBar - (each * i) : each;
                ChordSymbol? chord = ReadToken(tokens[i], previous, errors);
                items.Add(new ProgressionItem(chord, start, length));
                previous = chord ?? previous;
            }

            barStart += ticksPerBar;
        }

        return new ProgressionParseResult(items, errors, barStart);
    }

    /// <summary>解析結果からノートを作る。</summary>
    /// <param name="result">解析結果</param>
    /// <param name="startTick">置き始める位置</param>
    /// <param name="inversion">転回（0～2）</param>
    public static IReadOnlyList<NoteEvent> CreateNotes(ProgressionParseResult result, long startTick, int inversion)
    {
        ArgumentNullException.ThrowIfNull(result);
        var notes = new List<NoteEvent>();
        foreach (ProgressionItem item in result.Items)
        {
            if (item.Chord is not { } chord)
            {
                continue;
            }

            foreach (int note in ChordVoicing.GetNotes(chord, BaseRootNote + chord.Root, inversion))
            {
                notes.Add(new NoteEvent(startTick + item.StartTick, item.LengthTicks, note, DefaultVelocity));
            }
        }

        return notes;
    }

    private static ChordSymbol? ReadToken(string token, ChordSymbol? previous, List<string> errors)
    {
        if (token is "-" or "N.C." or "NC")
        {
            return null;
        }

        if (token == "%")
        {
            if (previous is null)
            {
                errors.Add("%（前のコードがありません）");
            }

            return previous;
        }

        if (ChordSymbol.TryParse(token, out ChordSymbol? chord))
        {
            return chord;
        }

        errors.Add(token);
        return null;
    }
}
