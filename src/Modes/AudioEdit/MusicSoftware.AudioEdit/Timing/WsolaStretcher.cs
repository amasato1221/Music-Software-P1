using MusicSoftware.Audio.Dsp;
using MusicSoftware.AudioEdit.Audio;

namespace MusicSoftware.AudioEdit.Timing;

/// <summary>
/// 音の高さを変えずに伸び縮みさせる（WSOLA：波形が似ている所を探してつなぐ重ね合わせ）。
/// <see cref="TimeMap"/> に従い、場所ごとに違う割合で伸び縮みできる（1音ずつの移動・クオンタイズ・全体の伸縮）。
/// 本体はシーケンサーと共用する <see cref="WsolaStretch"/>（Issue #166 で共用の音声部品へ移した）。
/// </summary>
public static class WsolaStretcher
{
    /// <summary>1つの切れ端の長さ（フレーム、48kHz で約 21ms）</summary>
    public const int WindowSize = WsolaStretch.WindowSize;

    /// <summary>切れ端を置く間隔（窓の半分）</summary>
    public const int Hop = WsolaStretch.Hop;

    /// <summary>似ている所を探す幅（前後それぞれ、フレーム）</summary>
    public const int Tolerance = WsolaStretch.Tolerance;

    /// <summary>
    /// 編集後の音を作る。何もしない対応なら元の音をそのまま返す。
    /// </summary>
    /// <param name="clip">元の音</param>
    /// <param name="map">対応（元の長さは音の長さと同じにすること）</param>
    /// <param name="cancellationToken">中止</param>
    public static AudioClip Render(AudioClip clip, TimeMap map, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(map);
        if (map.IsIdentity)
        {
            return clip;
        }

        return AudioClip.FromStereo(WsolaStretch.Render(clip.AsSpan(), map, cancellationToken));
    }
}
