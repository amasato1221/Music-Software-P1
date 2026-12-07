using MusicSoftware.Sampler.Engine;

namespace MusicSoftware.Sampler.Kits;

/// <summary>パッド1つ分の設定（音のデータ以外）。</summary>
/// <param name="Name">表示名（元のファイル名など）</param>
/// <param name="Region">切り出し範囲</param>
/// <param name="RootNote">元の音の高さ（0～127）</param>
/// <param name="Volume">音量（0～1）</param>
/// <param name="Gate">離したら止めるか</param>
/// <param name="AttackMs">立ち上がり（ミリ秒）</param>
/// <param name="ReleaseMs">余韻（ミリ秒）</param>
public sealed record PadSettings(string Name, SampleRegion Region, int RootNote, float Volume, bool Gate, double AttackMs, double ReleaseMs)
{
    /// <summary>初期値</summary>
    public static PadSettings Default { get; } = new(string.Empty, SampleRegion.Full, PadSound.DefaultRootNote, 0.8f, false, 0, 50);

    /// <summary>値を正しい範囲に直す。</summary>
    public PadSettings Normalize() => this with
    {
        Name = Name ?? string.Empty,
        Region = (Region ?? SampleRegion.Full).Normalize(),
        RootNote = Math.Clamp(RootNote, 0, 127),
        Volume = float.IsFinite(Volume) ? Math.Clamp(Volume, 0f, 1f) : Default.Volume,
        AttackMs = ClampMs(AttackMs),
        ReleaseMs = ClampMs(ReleaseMs),
    };

    private static double ClampMs(double ms) => double.IsFinite(ms) ? Math.Clamp(ms, 0, PadSound.MaxEnvelopeMs) : 0;
}

/// <summary>パッド1つ分（音のデータと設定）。</summary>
/// <param name="Buffer">音のデータ（空のパッドは null）</param>
/// <param name="Settings">設定</param>
public sealed record KitPad(SampleBuffer? Buffer, PadSettings Settings)
{
    /// <summary>空のパッド</summary>
    public static KitPad Empty { get; } = new(null, PadSettings.Default);

    /// <summary>音源へ渡す形にする（空なら null）。</summary>
    public PadSound? ToSound()
    {
        if (Buffer is null)
        {
            return null;
        }

        PadSettings s = Settings.Normalize();
        return new PadSound(Buffer, s.Region, s.RootNote, s.Volume, s.Gate, s.AttackMs, s.ReleaseMs);
    }
}

/// <summary>キット（パッド16個と鳴らし方）。</summary>
/// <param name="Pads">パッド（16個）</param>
/// <param name="Style">鳴らし方</param>
/// <param name="KeyboardPad">鍵盤で鳴らすパッド</param>
public sealed record SamplerKit(IReadOnlyList<KitPad> Pads, SamplerPlayStyle Style, int KeyboardPad)
{
    /// <summary>空のキット</summary>
    public static SamplerKit Empty { get; } = new(Enumerable.Repeat(KitPad.Empty, SamplerEngine.PadCount).ToArray(), SamplerPlayStyle.Pads, 0);

    /// <summary>音源へ渡す形にする。</summary>
    public KitSounds ToSounds() => new(Pads.Select(p => p.ToSound()).ToArray(), Style, KeyboardPad);
}
