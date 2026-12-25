
namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>採譜した音符の後処理。</summary>
public static class NoteCleanup
{
    /// <summary>
    /// 同時に1音だけにする（ベース・メロディ用）。強い音から順に置き、先に置いた音と重なる部分は削る。
    /// 削った残りが <paramref name="minSeconds"/> より短くなった音は捨てる。
    /// </summary>
    /// <returns>始まりの早い順</returns>
    public static IReadOnlyList<TranscribedNote> MakeMonophonic(IReadOnlyList<TranscribedNote> notes, double minSeconds)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minSeconds);
        var placed = new List<TranscribedNote>();
        foreach (TranscribedNote note in notes.OrderByDescending(n => n.Amplitude).ThenBy(n => n.StartSeconds).ThenBy(n => n.Note))
        {
            // 置いた音にかからない、いちばん長い隙間に収める
            (double Start, double End) bestGap = (0, 0);
            foreach ((double start, double end) in FreeGaps(placed, note.StartSeconds, note.EndSeconds))
            {
                if (end - start > bestGap.End - bestGap.Start)
                {
                    bestGap = (start, end);
                }
            }

            if (bestGap.End - bestGap.Start >= minSeconds)
            {
                placed.Add(note with { StartSeconds = bestGap.Start, EndSeconds = bestGap.End });
            }
        }

        return placed.OrderBy(n => n.StartSeconds).ToList();
    }

    /// <summary>[from, to) のうち、置いた音にかからない区間。</summary>
    internal static IEnumerable<(double Start, double End)> FreeGaps(IReadOnlyList<TranscribedNote> placed, double from, double to)
    {
        double cursor = from;
        foreach (TranscribedNote other in placed.Where(p => p.EndSeconds > from && p.StartSeconds < to).OrderBy(p => p.StartSeconds))
        {
            if (other.StartSeconds > cursor)
            {
                yield return (cursor, other.StartSeconds);
            }

            cursor = Math.Max(cursor, other.EndSeconds);
        }

        if (cursor < to)
        {
            yield return (cursor, to);
        }
    }
}

/// <summary>秒を拍にして、必要ならグリッドに揃える。</summary>
public static class BeatPlacement
{
    /// <summary>秒を拍にする。</summary>
    public static double ToBeats(double seconds, double tempo) => seconds * tempo / 60;

    /// <summary>
    /// 音符を拍にする。<paramref name="gridBeats"/> が 0 より大きければ、始まりと終わりをグリッドに揃える（長さは最低1グリッド）。
    /// </summary>
    /// <param name="startSeconds">始まり（秒）</param>
    /// <param name="endSeconds">終わり（秒）</param>
    /// <param name="tempo">テンポ（BPM）</param>
    /// <param name="gridBeats">グリッドの拍数（0 は揃えない）</param>
    /// <param name="leadInBeats">曲の頭の前に足す拍数（<see cref="BeatGrid.LeadInBeats"/>。曲の拍の頭を整数の拍にそろえる）</param>
    public static (double StartBeat, double LengthBeats) Place(double startSeconds, double endSeconds, double tempo, double gridBeats, double leadInBeats = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tempo);
        double start = Math.Max(0, ToBeats(startSeconds, tempo) + leadInBeats);
        double end = Math.Max(start, ToBeats(endSeconds, tempo) + leadInBeats);
        if (gridBeats <= 0)
        {
            return (start, end - start);
        }

        double snappedStart = Math.Round(start / gridBeats) * gridBeats;
        double snappedEnd = Math.Max(snappedStart + gridBeats, Math.Round(end / gridBeats) * gridBeats);
        return (snappedStart, snappedEnd - snappedStart);
    }

    /// <summary>強さの下限（パートの中でいちばん弱い音もこのくらいで鳴らす）</summary>
    public const double MinRelativeStrength = 0.25;

    /// <summary>
    /// パートの中の音の大きさ（<paramref name="amplitude"/>）を、そのパートでいちばん大きい音（<paramref name="loudest"/>）を基準にした強さ（0.25～1）にする。
    /// 曲全体の絶対値で決めると、静かなパートは全部弱く、強弱の差も出にくいため。
    /// </summary>
    public static double RelativeStrength(double amplitude, double loudest) =>
        loudest <= 0 ? 1 : MinRelativeStrength + (1 - MinRelativeStrength) * Math.Clamp(amplitude / loudest, 0, 1);

    /// <summary>強さ（0～1）を MIDI の強さ（1～127）にする。</summary>
    public static int ToVelocity(double strength) => Math.Clamp((int)Math.Round(127 * strength), 1, 127);
}
