namespace MusicSoftware.AudioEdit.Pitch;

/// <summary>
/// 1音分の編集内容（変更しない値。画面の編集のたびに作り直す）。
/// </summary>
/// <param name="Segment">音の区間</param>
/// <param name="Shift">上下に動かす量（半音、-24～+24）</param>
/// <param name="Correction">正しい音へ寄せる割合（0～1。1 で中心がちょうど半音の位置になる）</param>
/// <param name="Vibrato">ビブラート（中心からの揺れ）の大きさ（0～2。1 で元のまま、0 で揺れなし）</param>
public sealed record PitchNoteEdit(PitchSegment Segment, int Shift = 0, double Correction = 0, double Vibrato = 1)
{
    /// <summary>上下に動かせる量の上限（半音）</summary>
    public const int MaxShift = 24;

    /// <summary>ビブラートの大きさの上限</summary>
    public const double MaxVibrato = 2;

    /// <summary>元の音の中心に一番近い半音（ノート番号）</summary>
    public int NearestNote => (int)Math.Round(Segment.Center, MidpointRounding.AwayFromZero);

    /// <summary>編集後の目標の音（ノート番号、寄せる割合が 1 のときの中心）</summary>
    public int TargetNote => NearestNote + Shift;

    /// <summary>編集後の音程の中心（小数のノート番号）</summary>
    public double EditedCenter => Segment.Center + Correction * (NearestNote - Segment.Center) + Shift;

    /// <summary>何か編集されているか</summary>
    public bool HasEdits => Shift != 0 || Correction != 0 || Vibrato != 1;

    /// <summary>範囲外の値を収めた写しを返す。</summary>
    public PitchNoteEdit Clamped() => this with
    {
        Shift = Math.Clamp(Shift, -MaxShift, MaxShift),
        Correction = double.IsNaN(Correction) ? 0 : Math.Clamp(Correction, 0, 1),
        Vibrato = double.IsNaN(Vibrato) ? 1 : Math.Clamp(Vibrato, 0, MaxVibrato),
    };

    /// <summary>
    /// その区切りでかける音程の変化（半音）。元の音程 original が NaN（音程なし）のときは中心の変化だけ。
    /// </summary>
    public double ShiftAt(float original)
    {
        double centerShift = EditedCenter - Segment.Center;
        if (float.IsNaN(original))
        {
            return centerShift;
        }

        // 中心からの揺れを Vibrato 倍にする：変化 = (Vibrato - 1) × 揺れ
        return centerShift + (Vibrato - 1) * (original - Segment.Center);
    }

    /// <summary>その区切りの編集後の音程（元の音程が NaN なら NaN）。</summary>
    public double EditedNoteAt(float original) => float.IsNaN(original) ? double.NaN : original + ShiftAt(original);
}

/// <summary>編集内容から、区切りごとにかける音程の変化（半音）の線を作る。</summary>
public static class PitchShiftCurve
{
    /// <summary>なめらかにする幅（区切り数、30ms）。音の境目で変化が急に飛ばないようにする。</summary>
    public const int SmoothFrames = 3;

    /// <summary>作る。音の区間の外は 0（変えない）。</summary>
    public static float[] Build(PitchTrack track, IReadOnlyList<PitchNoteEdit> notes)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(notes);
        var raw = new float[track.FrameCount];
        foreach (PitchNoteEdit note in notes)
        {
            if (!note.HasEdits)
            {
                continue;
            }

            int start = Math.Max(0, note.Segment.StartFrame);
            int end = Math.Min(track.FrameCount, note.Segment.EndFrame);
            for (int f = start; f < end; f++)
            {
                raw[f] = (float)note.ShiftAt(track[f]);
            }
        }

        // 移動平均でなめらかにする（端は範囲内の値だけで平均）
        var smooth = new float[raw.Length];
        int half = SmoothFrames / 2;
        for (int f = 0; f < raw.Length; f++)
        {
            int from = Math.Max(0, f - half);
            int to = Math.Min(raw.Length - 1, f + half);
            float sum = 0;
            for (int i = from; i <= to; i++)
            {
                sum += raw[i];
            }

            smooth[f] = sum / (to - from + 1);
        }

        return smooth;
    }
}
