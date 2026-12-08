namespace MusicSoftware.Recorder.Comping;

/// <summary>完成版の1区間（StartFrame 以上 EndFrame 未満でテイク Take を使う）。</summary>
public sealed record CompSegment(long StartFrame, long EndFrame, int Take)
{
    /// <summary>区間のフレーム数</summary>
    public long Length => EndFrame - StartFrame;
}

/// <summary>
/// どの区間にどのテイクを使うか。区間は重ならず、すき間なく 0～Length を覆う。
/// 隣り合う同じテイクの区間は1つにまとめる。
/// </summary>
public sealed class CompSelection
{
    private readonly List<CompSegment> _segments = new();

    /// <summary>全体を1つのテイクで作る。</summary>
    public CompSelection(long length, int take)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(length, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(take, 0);
        Length = length;
        _segments.Add(new CompSegment(0, length, take));
    }

    /// <summary>全体の長さ（フレーム）</summary>
    public long Length { get; }

    /// <summary>区間（先頭から順）</summary>
    public IReadOnlyList<CompSegment> Segments => _segments;

    /// <summary>保存した区間から作る。区間がおかしければ fallbackTake で全体を使う。</summary>
    public static CompSelection FromSegments(long length, IEnumerable<CompSegment>? segments, int fallbackTake)
    {
        var selection = new CompSelection(length, fallbackTake);
        if (segments is null)
        {
            return selection;
        }

        foreach (CompSegment s in segments)
        {
            if (s.Take > 0)
            {
                selection.Assign(s.StartFrame, s.EndFrame, s.Take);
            }
        }

        return selection;
    }

    /// <summary>区間 [start, end) にテイクを使う。範囲は 0～Length に収める。長さ 0 なら何もしない。</summary>
    /// <returns>選択が変わったか</returns>
    public bool Assign(long start, long end, int take)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(take, 0);
        if (start > end)
        {
            (start, end) = (end, start);
        }

        start = Math.Clamp(start, 0, Length);
        end = Math.Clamp(end, 0, Length);
        if (start == end)
        {
            return false;
        }

        var result = new List<CompSegment>(_segments.Count + 2);
        foreach (CompSegment s in _segments)
        {
            if (s.EndFrame <= start || s.StartFrame >= end)
            {
                result.Add(s);
                continue;
            }

            // 重なる区間は、範囲の外にはみ出した部分だけ残す
            if (s.StartFrame < start)
            {
                result.Add(s with { EndFrame = start });
            }

            if (s.EndFrame > end)
            {
                result.Add(s with { StartFrame = end });
            }
        }

        result.Add(new CompSegment(start, end, take));
        result.Sort((a, b) => a.StartFrame.CompareTo(b.StartFrame));
        List<CompSegment> merged = Merge(result);
        bool changed = !merged.SequenceEqual(_segments);
        _segments.Clear();
        _segments.AddRange(merged);
        return changed;
    }

    /// <summary>そのフレームで使うテイク（範囲外は端の区間）</summary>
    public int TakeAt(long frame)
    {
        foreach (CompSegment s in _segments)
        {
            if (frame < s.EndFrame)
            {
                return s.Take;
            }
        }

        return _segments[^1].Take;
    }

    /// <summary>使っているテイクの番号（重なりなし、小さい順）</summary>
    public IReadOnlyList<int> UsedTakes() => _segments.Select(s => s.Take).Distinct().Order().ToList();

    private static List<CompSegment> Merge(List<CompSegment> sorted)
    {
        var merged = new List<CompSegment>(sorted.Count);
        foreach (CompSegment s in sorted)
        {
            // 区間はすき間なく並んでいるので、同じテイクが続けばつなげてよい
            if (merged.Count > 0 && merged[^1].Take == s.Take)
            {
                merged[^1] = merged[^1] with { EndFrame = s.EndFrame };
            }
            else
            {
                merged.Add(s);
            }
        }

        return merged;
    }
}
