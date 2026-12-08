using MusicSoftware.Audio.Abstractions;

namespace MusicSoftware.Sequencer.Drums;

/// <summary>
/// シーケンサーで使う楽器の作成元。ドラムの音色名（「ドラム: 」「ドラム音: 」）は内蔵のドラム音源で、
/// それ以外はシンセ・サンプラー（共通の作成元）で鳴らす。
/// 作った楽器の音色を、ドラムとそれ以外の間で切り替えるときは、楽器を作り直すこと（<see cref="IsSameKind"/>）。
/// </summary>
public sealed class SequencerInstrumentFactory : ISynthesizerFactory
{
    private readonly ISynthesizerFactory _inner;

    /// <summary>作成する。</summary>
    /// <param name="inner">シンセ・サンプラーの作成元</param>
    /// <param name="drums">ドラムの音の置き場所</param>
    public SequencerInstrumentFactory(ISynthesizerFactory inner, DrumLibrary drums)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        Drums = drums ?? throw new ArgumentNullException(nameof(drums));
    }

    /// <summary>ドラムの音の置き場所</summary>
    public DrumLibrary Drums { get; }

    /// <summary>楽器が、その音色名をそのまま読み込める種類か（ドラム音源とドラムの音色名、またはそれ以外どうし）。</summary>
    public static bool IsSameKind(ISynthesizer synth, string? presetName)
    {
        ArgumentNullException.ThrowIfNull(synth);
        return (synth is DrumPlayer) == DrumLibrary.IsDrumPreset(presetName);
    }

    /// <inheritdoc />
    public ISynthesizer Create(string? presetName = null) =>
        DrumLibrary.IsDrumPreset(presetName) ? new DrumPlayer(Drums, presetName) : _inner.Create(presetName);

    /// <summary>選べる音色名（シンセ・サンプラーの音色、ドラムの音色の順）。</summary>
    public IReadOnlyList<string> PresetNames() => InnerPresetNames().Concat(Drums.PresetNames).ToArray();

    /// <summary>シンセ・サンプラーの音色名の一覧。</summary>
    public IReadOnlyList<string> InnerPresetNames()
    {
        using ISynthesizer probe = _inner.Create();
        return probe.PresetNames.ToArray();
    }
}
