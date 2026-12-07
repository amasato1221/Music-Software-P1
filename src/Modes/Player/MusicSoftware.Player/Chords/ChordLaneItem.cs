namespace MusicSoftware.Player.Chords;

/// <summary>コードの帯の1区間（画面の描画用）。</summary>
/// <param name="StartRatio">始まり（曲全体に対する割合 0～1）</param>
/// <param name="EndRatio">終わり（0～1）</param>
/// <param name="Name">表示名（移調済み）</param>
public sealed record ChordLaneItem(double StartRatio, double EndRatio, string Name);
