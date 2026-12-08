using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Accompaniment;

/// <summary>コードトラックに置かれたコード（読めたもの）。</summary>
/// <param name="Start">開始ティック</param>
/// <param name="End">終わりのティック</param>
/// <param name="Chord">コード</param>
internal sealed record PlacedChord(long Start, long End, ChordSymbol Chord);

/// <summary>
/// 伴奏を作るときの共通の情報（拍・小節の長さ、激しさの段階、乱数）と、ノートの書き込み。
/// ノートはコードが置かれている位置だけに書き、コードの終わりで切る。
/// </summary>
internal sealed class Performance
{
    private readonly List<NoteEvent> _notes = new();

    /// <summary>作成する。</summary>
    public Performance(AccompanimentSettings settings, IReadOnlyList<PlacedChord> chords, int numerator, long ticksPerBeat)
    {
        Settings = settings;
        Chords = chords;
        Numerator = numerator;
        Beat = ticksPerBeat;
        Bar = ticksPerBeat * numerator;
        Eighth = Math.Max(1, ticksPerBeat / 2);
        Sixteenth = Math.Max(1, ticksPerBeat / 4);
        Level = AccompanimentGenerator.Level(settings.Intensity);
        Random = new Random(settings.Seed);
        SpanStart = chords.Min(c => c.Start);
        SpanEnd = chords.Max(c => c.End);
    }

    /// <summary>設定</summary>
    public AccompanimentSettings Settings { get; }

    /// <summary>ジャンル</summary>
    public AccompanimentGenre Genre => Settings.Genre;

    /// <summary>スタイル（0～2）</summary>
    public int Style => Settings.Style;

    /// <summary>コード（位置順）</summary>
    public IReadOnlyList<PlacedChord> Chords { get; }

    /// <summary>拍子の分子</summary>
    public int Numerator { get; }

    /// <summary>1拍のティック数</summary>
    public long Beat { get; }

    /// <summary>1小節のティック数</summary>
    public long Bar { get; }

    /// <summary>8分音符（1拍の半分）のティック数</summary>
    public long Eighth { get; }

    /// <summary>16分音符（1拍の 1/4）のティック数</summary>
    public long Sixteenth { get; }

    /// <summary>激しさの段階（0=シンプル、1=ふつう、2=手数多め）</summary>
    public int Level { get; }

    /// <summary>乱数（設定の種から作るので、同じ設定なら同じ結果になる）</summary>
    public Random Random { get; }

    /// <summary>コードトラックの始まり</summary>
    public long SpanStart { get; }

    /// <summary>コードトラックの終わり</summary>
    public long SpanEnd { get; }

    /// <summary>書き込んだノート（位置順・音の低い順）</summary>
    public IReadOnlyList<NoteEvent> Notes => _notes.OrderBy(n => n.StartTick).ThenBy(n => n.Note).ToArray();

    /// <summary>位置で鳴っているコード（なければ null）。</summary>
    public PlacedChord? ChordAt(long tick) => Chords.FirstOrDefault(c => c.Start <= tick && tick < c.End);

    /// <summary>このコードのすぐ後に続くコード（間が空いていれば null）。</summary>
    public PlacedChord? NextChord(PlacedChord chord) => Chords.FirstOrDefault(c => c.Start == chord.End);

    /// <summary>コードトラックにかかる小節の頭（ティック）。</summary>
    public IEnumerable<long> BarStarts()
    {
        for (long bar = FloorTo(SpanStart, Bar); bar < SpanEnd; bar += Bar)
        {
            yield return bar;
        }
    }

    /// <summary>
    /// コードの範囲の中で、小節の頭から数えて step ごと（phase だけずらす）の位置を返す。
    /// includeStart なら、コードの始まりも必ず含める（途中で始まるコードでも最初の音を鳴らすため）。
    /// </summary>
    public IReadOnlyList<long> Positions(PlacedChord chord, long step, long phase = 0, bool includeStart = true)
    {
        var set = new SortedSet<long>();
        if (includeStart)
        {
            set.Add(chord.Start);
        }

        long first = FloorTo(chord.Start - phase, step) + phase;
        if (first < chord.Start)
        {
            first += step;
        }

        for (long t = first; t < chord.End; t += step)
        {
            set.Add(t);
        }

        return set.ToArray();
    }

    /// <summary>
    /// ノートを書く。コードのない位置には書かず、長さはコードの終わりで切る。
    /// 強さは「強さ」のつまみで大きさを変え、少しだけばらつかせる。
    /// </summary>
    /// <returns>書いたら true</returns>
    public bool Add(long tick, long length, int note, int baseVelocity)
    {
        if (ChordAt(tick) is not { } chord || !NoteUtil.IsValid(note))
        {
            return false;
        }

        long len = Math.Min(Math.Max(1, length), chord.End - tick);
        int velocity = AccompanimentGenerator.Velocity(baseVelocity, Settings.Loudness) + Random.Next(-4, 5);
        _notes.Add(new NoteEvent(tick, len, note, Math.Clamp(velocity, 1, 127)));
        return true;
    }

    /// <summary>確率 probability で true を返す。</summary>
    public bool Chance(double probability) => Random.NextDouble() < probability;

    /// <summary>value 以下で最大の step の倍数（負の値でも切り捨て）。</summary>
    internal static long FloorTo(long value, long step)
    {
        long q = value / step;
        if (value % step != 0 && value < 0)
        {
            q--;
        }

        return q * step;
    }
}
