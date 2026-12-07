namespace MusicSoftware.Player.Models;

/// <summary>リピートの種類</summary>
public enum RepeatMode
{
    /// <summary>リピートなし（最後の曲が終わったら停止）</summary>
    None,

    /// <summary>全曲リピート（最後の曲の次は先頭へ）</summary>
    All,

    /// <summary>1曲リピート（同じ曲を繰り返す）</summary>
    One,
}
