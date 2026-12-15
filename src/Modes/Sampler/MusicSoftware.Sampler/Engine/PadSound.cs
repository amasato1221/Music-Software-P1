namespace MusicSoftware.Sampler.Engine;

/// <summary>パッド1つ分の鳴らし方。作成後は変更しない（音声スレッドへそのまま渡す）。</summary>
/// <param name="Buffer">音のデータ</param>
/// <param name="Region">切り出し範囲</param>
/// <param name="RootNote">元の音の高さ（この鍵盤で弾くと元の高さで鳴る）</param>
/// <param name="Volume">音量（0～1）</param>
/// <param name="Gate">true なら離すと止まる。false なら最後まで鳴らす（ループ時は離すと止まる）</param>
/// <param name="AttackMs">立ち上がり（ミリ秒）</param>
/// <param name="ReleaseMs">余韻（ミリ秒）</param>
public sealed record PadSound(SampleBuffer Buffer, SampleRegion Region, int RootNote, float Volume, bool Gate, double AttackMs, double ReleaseMs)
{
    /// <summary>元の音の高さの既定値（C4）</summary>
    public const int DefaultRootNote = 60;

    /// <summary>立ち上がり・余韻の上限（ミリ秒）</summary>
    public const double MaxEnvelopeMs = 5000;

    /// <summary>同時に鳴らさない組の数（1～この値。0 は組なし）</summary>
    public const int MaxChokeGroup = 8;

    /// <summary>左右の位置（-1＝左 ～ 0＝中央 ～ 1＝右）</summary>
    public float Pan { get; init; }

    /// <summary>音の高さのずれ（半音。微調整のセントを 1/100 にして足した値）。パッドでも鍵盤でも効く</summary>
    public double Detune { get; init; }

    /// <summary>同時に鳴らさない組（0＝組なし、1～8）。同じ組の別のパッドを鳴らすと、前の音を短く止める</summary>
    public int ChokeGroup { get; init; }

    /// <summary>逆再生するか（切り出し範囲・ループは逆向きにそのまま効く）</summary>
    public bool Reverse { get; init; }

    /// <summary>離したら止まるかどうか（Gate かループ中なら止まる）</summary>
    public bool StopsOnRelease => Gate || Region.LoopEnabled;
}
