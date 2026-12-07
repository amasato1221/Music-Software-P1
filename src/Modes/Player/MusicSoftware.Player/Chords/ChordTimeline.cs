namespace MusicSoftware.Player.Chords;

/// <summary>コードの区間。</summary>
/// <param name="Start">始まり</param>
/// <param name="End">終わり</param>
/// <param name="Chord">コード（コードなしは null）</param>
public sealed record ChordSegment(TimeSpan Start, TimeSpan End, ChordCandidate? Chord);

/// <summary>
/// 曲全体のコードの並び。フレームごとの判定結果から、短い揺れをならして区間にまとめる。
/// </summary>
public sealed class ChordTimeline
{
    /// <summary>空の並び</summary>
    public static readonly ChordTimeline Empty = new(Array.Empty<ChordSegment>());

    private readonly ChordSegment[] _segments;

    /// <summary>区間から作る（始まりの順に並んでいること）。</summary>
    public ChordTimeline(IReadOnlyList<ChordSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        _segments = segments.ToArray();
    }

    /// <summary>区間</summary>
    public IReadOnlyList<ChordSegment> Segments => _segments;

    /// <summary>
    /// フレームごとの判定結果（候補の番号、コードなしは -1）から作る。
    /// 1. 前後 smoothRadius フレームの多数決でならす（同数なら元の値を残す）
    /// 2. 同じコードが続くフレームを1つの区間にまとめる
    /// 3. minFrames フレームより短い区間は前の区間に含める（先頭なら次の区間）
    /// </summary>
    public static ChordTimeline FromFrames(IReadOnlyList<int> frames, IReadOnlyList<ChordCandidate> candidates, TimeSpan hop, int smoothRadius = 2, int minFrames = 3)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(hop, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(smoothRadius);
        ArgumentOutOfRangeException.ThrowIfLessThan(minFrames, 1);
        if (frames.Count == 0)
        {
            return Empty;
        }

        int[] smoothed = Smooth(frames, smoothRadius);

        // 続くフレームをまとめる（開始フレーム, 長さ, 番号）
        var runs = new List<(int Start, int Length, int Label)>();
        for (int i = 0; i < smoothed.Length; i++)
        {
            if (runs.Count > 0 && runs[^1].Label == smoothed[i])
            {
                runs[^1] = (runs[^1].Start, runs[^1].Length + 1, runs[^1].Label);
            }
            else
            {
                runs.Add((i, 1, smoothed[i]));
            }
        }

        // 短い区間を隣へ含める
        var merged = new List<(int Start, int Length, int Label)>();
        foreach (var run in runs)
        {
            if (run.Length < minFrames && merged.Count > 0)
            {
                merged[^1] = (merged[^1].Start, merged[^1].Length + run.Length, merged[^1].Label);
            }
            else if (merged.Count > 0 && merged[^1].Length < minFrames)
            {
                // 先頭の短い区間は次の区間へ
                merged[^1] = (merged[^1].Start, merged[^1].Length + run.Length, run.Label);
            }
            else if (merged.Count > 0 && merged[^1].Label == run.Label)
            {
                merged[^1] = (merged[^1].Start, merged[^1].Length + run.Length, run.Label);
            }
            else
            {
                merged.Add(run);
            }
        }

        var segments = merged
            .Select(r => new ChordSegment(hop * r.Start, hop * (r.Start + r.Length), r.Label >= 0 ? candidates[r.Label] : null))
            .ToList();
        return new ChordTimeline(segments);
    }

    /// <summary>その時刻の区間の番号（範囲外は -1）。</summary>
    public int IndexAt(TimeSpan time)
    {
        int low = 0, high = _segments.Length - 1;
        while (low <= high)
        {
            int mid = (low + high) / 2;
            if (time < _segments[mid].Start)
            {
                high = mid - 1;
            }
            else if (time >= _segments[mid].End)
            {
                low = mid + 1;
            }
            else
            {
                return mid;
            }
        }

        return -1;
    }

    /// <summary>その時刻のコード（なければ null）。</summary>
    public ChordSegment? At(TimeSpan time)
    {
        int index = IndexAt(time);
        return index >= 0 ? _segments[index] : null;
    }

    /// <summary>その時刻より後で、最初にコードがある区間（なければ null）。</summary>
    public ChordSegment? NextChord(TimeSpan time)
    {
        int index = IndexAt(time);
        int start = index >= 0 ? index + 1 : FirstStartingAfter(time);
        for (int i = start; i < _segments.Length; i++)
        {
            if (_segments[i].Chord is not null)
            {
                return _segments[i];
            }
        }

        return null;
    }

    private int FirstStartingAfter(TimeSpan time)
    {
        for (int i = 0; i < _segments.Length; i++)
        {
            if (_segments[i].Start > time)
            {
                return i;
            }
        }

        return _segments.Length;
    }

    private static int[] Smooth(IReadOnlyList<int> frames, int radius)
    {
        var result = new int[frames.Count];
        var counts = new Dictionary<int, int>();
        for (int i = 0; i < frames.Count; i++)
        {
            counts.Clear();
            int from = Math.Max(0, i - radius);
            int to = Math.Min(frames.Count - 1, i + radius);
            for (int j = from; j <= to; j++)
            {
                counts[frames[j]] = counts.GetValueOrDefault(frames[j]) + 1;
            }

            int best = frames[i];
            int bestCount = counts[best];
            foreach (var (label, count) in counts)
            {
                if (count > bestCount)
                {
                    best = label;
                    bestCount = count;
                }
            }

            result[i] = best;
        }

        return result;
    }
}
