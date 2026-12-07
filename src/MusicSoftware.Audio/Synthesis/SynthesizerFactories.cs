using MusicSoftware.Audio.Abstractions;

namespace MusicSoftware.Audio.Synthesis;

/// <summary>仮の楽器（サイン波）を作る。</summary>
public sealed class SineSynthesizerFactory : ISynthesizerFactory
{
    /// <inheritdoc />
    public ISynthesizer Create(string? presetName = null) => new SineSynthesizer();
}

/// <summary>
/// ISynthesizerFactory の中継。モードが作られる前に ModeContext へ渡し、
/// シンセのモード（IModeModule）が ISynthesizerFactory も実装していれば、シェルが本物をつなぐ。
/// つながるまでは仮の楽器（サイン波）を返す。
/// </summary>
public sealed class SynthesizerFactoryProxy : ISynthesizerFactory
{
    private readonly ISynthesizerFactory _fallback;

    /// <summary>作成する。</summary>
    public SynthesizerFactoryProxy(ISynthesizerFactory? fallback = null)
    {
        _fallback = fallback ?? new SineSynthesizerFactory();
    }

    /// <summary>本物の作成元（未設定なら null）</summary>
    public ISynthesizerFactory? Target { get; set; }

    /// <inheritdoc />
    public ISynthesizer Create(string? presetName = null) => (Target ?? _fallback).Create(presetName);
}
