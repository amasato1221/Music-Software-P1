namespace MusicSoftware.AudioEdit.Pitch;

/// <summary>1音分の区間。</summary>
/// <param name="StartFrame">始まりの区切り（ピッチの線の番号）</param>
/// <param name="EndFrame">終わりの区切り（含まない）</param>
/// <param name="Center">音程の中心（区間内の音程の中央値、小数のノート番号）</param>
public sealed record PitchSegment(int StartFrame, int EndFrame, double Center)
{
    /// <summary>区切りの数</summary>
    public int Length => EndFrame - StartFrame;
}

/// <summary>
/// ピッチの線を1音ずつの区間に分ける。
/// 音程のない所が続いたら区切り、音程が中心から大きく離れた状態が続いたら別の音とみなす。
/// ビブラート（中心の上下に揺れる）は離れた状態が続かないので1音のままになる。
/// </summary>
public static class NoteSegmenter
{
    /// <summary>別の音とみなす中心からの離れ具合（半音）</summary>
    public const double SplitThreshold = 0.75;

    /// <summary>離れた状態がこの区切り数（30ms）続いたら別の音にする</summary>
    public const int SplitFrames = 3;

    /// <summary>音程のない所がこの区切り数（20ms）までなら同じ音として続ける</summary>
    public const int MaxGapFrames = 2;

    /// <summary>これより短い音（50ms 未満）は捨てる</summary>
    public const int MinFrames = 5;

    /// <summary>区間に分ける。</summary>
    public static IReadOnlyList<PitchSegment> Segment(PitchTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var result = new List<PitchSegment>();
        var current = new List<(int Frame, float Note)>();
        int pendingIndex = -1;   // 中心から離れ始めた所（current の添字）
        int gap = 0;

        for (int f = 0; f < track.FrameCount; f++)
        {
            float note = track[f];
            if (float.IsNaN(note))
            {
                gap++;
                if (gap > MaxGapFrames && current.Count > 0)
                {
                    Close(current, current.Count, result);
                    current.Clear();
                    pendingIndex = -1;
                }

                continue;
            }

            gap = 0;
            if (current.Count > 0)
            {
                int stableCount = pendingIndex >= 0 ? pendingIndex : current.Count;
                double reference = Median(current, 0, stableCount);
                if (Math.Abs(note - reference) > SplitThreshold)
                {
                    if (pendingIndex < 0)
                    {
                        pendingIndex = current.Count;
                    }

                    if (current.Count - pendingIndex + 1 >= SplitFrames)
                    {
                        // 離れた所から先を新しい音にする
                        var rest = current.GetRange(pendingIndex, current.Count - pendingIndex);
                        Close(current, pendingIndex, result);
                        current.Clear();
                        current.AddRange(rest);
                        pendingIndex = -1;
                    }
                }
                else
                {
                    pendingIndex = -1;
                }
            }

            current.Add((f, note));
        }

        Close(current, current.Count, result);
        return result;
    }

    /// <summary>current の先頭から count 個を1音として加える（短すぎるものは捨てる）。</summary>
    private static void Close(List<(int Frame, float Note)> current, int count, List<PitchSegment> result)
    {
        if (count == 0)
        {
            return;
        }

        int start = current[0].Frame;
        int end = current[count - 1].Frame + 1;
        if (end - start < MinFrames)
        {
            return;
        }

        result.Add(new PitchSegment(start, end, Median(current, 0, count)));
    }

    private static double Median(List<(int Frame, float Note)> values, int start, int count)
    {
        var sorted = new float[count];
        for (int i = 0; i < count; i++)
        {
            sorted[i] = values[start + i].Note;
        }

        Array.Sort(sorted);
        return count % 2 == 1 ? sorted[count / 2] : (sorted[count / 2 - 1] + sorted[count / 2]) / 2.0;
    }
}
