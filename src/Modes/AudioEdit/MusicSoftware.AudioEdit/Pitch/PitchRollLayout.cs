namespace MusicSoftware.AudioEdit.Pitch;

/// <summary>
/// 音程ページのピアノロールの座標計算。横は音全体を幅いっぱいに（横スクロールなし）、
/// 縦は LowestNote～HighestNote を高さいっぱいに並べる（上ほど高い音）。
/// </summary>
/// <param name="Width">描く幅（px）</param>
/// <param name="Height">描く高さ（px）</param>
/// <param name="DurationSeconds">音の長さ（秒）</param>
/// <param name="LowestNote">一番下の行のノート番号</param>
/// <param name="HighestNote">一番上の行のノート番号</param>
public readonly record struct PitchRollLayout(double Width, double Height, double DurationSeconds, int LowestNote, int HighestNote)
{
    /// <summary>行の数</summary>
    public int Rows => Math.Max(1, HighestNote - LowestNote + 1);

    /// <summary>1行（半音）の高さ（px）</summary>
    public double RowHeight => Height / Rows;

    /// <summary>時刻（秒）→ 横位置（px）</summary>
    public double X(double seconds) => DurationSeconds <= 0 ? 0 : seconds / DurationSeconds * Width;

    /// <summary>横位置（px）→ 時刻（秒）。幅の外は端に収める。</summary>
    public double SecondsAt(double x) => Width <= 0 ? 0 : Math.Clamp(x / Width, 0, 1) * DurationSeconds;

    /// <summary>音程（小数のノート番号）→ 縦位置（px、その音の行の中心）</summary>
    public double Y(double note) => (HighestNote - note + 0.5) * RowHeight;

    /// <summary>縦の移動量（px、下向きが正）→ 半音の変化（上が正、四捨五入）</summary>
    public int SemitonesForDrag(double deltaY) =>
        RowHeight <= 0 ? 0 : (int)Math.Round(-deltaY / RowHeight, MidpointRounding.AwayFromZero);
}
