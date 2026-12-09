using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Drums;

/// <summary>
/// シーケンサーで使う楽器の作成元。ドラムの音色名（「ドラム: 」「ドラム音: 」）は内蔵のドラム音源で、
/// それ以外はシンセ・サンプラー（共通の作成元）で鳴らす。トラックに VST3 の楽器が指定されていればそれを使う（<see cref="CreateFor"/>）。
/// 作った楽器の音色を、ドラムとそれ以外の間で切り替えるときは、楽器を作り直すこと（<see cref="IsSameKind"/>）。
/// </summary>
public sealed class SequencerInstrumentFactory : ISynthesizerFactory
{
    private readonly ISynthesizerFactory _inner;

    /// <summary>作成する。</summary>
    /// <param name="inner">シンセ・サンプラーの作成元</param>
    /// <param name="drums">ドラムの音の置き場所</param>
    /// <param name="vst3Host">VST3 の楽器・エフェクトを読み込むホスト（null なら使えない扱い）</param>
    public SequencerInstrumentFactory(ISynthesizerFactory inner, DrumLibrary drums, IVst3Host? vst3Host = null)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        Drums = drums ?? throw new ArgumentNullException(nameof(drums));
        Vst3Host = vst3Host ?? UnsupportedVst3Host.Instance;
    }

    /// <summary>VST3 の楽器・エフェクトを読み込むホスト</summary>
    public IVst3Host Vst3Host { get; }

    /// <summary>ドラムの音の置き場所</summary>
    public DrumLibrary Drums { get; }

    /// <summary>
    /// 楽器が、その音色名をそのまま読み込める種類か（ドラム音源とドラムの音色名、またはそれ以外どうし）。
    /// VST3 の楽器は音色名では切り替えられないので、いつも false（作り直す）。
    /// </summary>
    public static bool IsSameKind(ISynthesizer synth, string? presetName)
    {
        ArgumentNullException.ThrowIfNull(synth);
        return synth is not Vst3Instrument && (synth is DrumPlayer) == DrumLibrary.IsDrumPreset(presetName);
    }

    /// <summary>
    /// トラックの楽器を作る。VST3 の楽器が指定されていれば読み込む（読み込めなくても作り、無音で鳴らす。理由は LastError）。
    /// VST3 の読み込みは UI スレッドで行うので、書き出しのスレッドから呼ぶときは UI スレッドを止めないこと。
    /// </summary>
    public ISynthesizer CreateFor(SequencerTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.IsAudio)
        {
            return new SilentSynthesizer();
        }

        if (track.InstrumentPlugin is { IsValid: true } plugin)
        {
            var instrument = new Vst3Instrument(Vst3Host, plugin);
            instrument.EnsureLoaded();
            return instrument;
        }

        return Create(track.InstrumentPreset);
    }

    /// <summary>
    /// 書き出しなどで、作成元からトラックの楽器を作る（シーケンサーの作成元なら VST3 の楽器も使う）。
    /// </summary>
    public static ISynthesizer CreateFor(ISynthesizerFactory factory, SequencerTrack track)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(track);
        if (factory is SequencerInstrumentFactory instruments)
        {
            return instruments.CreateFor(track);
        }

        return track.IsAudio ? new SilentSynthesizer() : factory.Create(track.InstrumentPreset);
    }

    /// <summary>作成元が持つ VST3 ホスト（シーケンサーの作成元でなければ null）。</summary>
    public static IVst3Host? HostOf(ISynthesizerFactory factory) => (factory as SequencerInstrumentFactory)?.Vst3Host;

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
