using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Preview;

/// <summary>
/// 素材の試聴。同時に鳴らすのは1つだけで、新しく鳴らすと前の音は止める。
/// 音声ファイルはそのまま、シンセ音色は短いフレーズ、キットは最初の4パッドを順に鳴らす。
/// </summary>
public sealed class AssetPreviewer : IDisposable
{
    /// <summary>シンセ音色の試聴フレーズ（ド・ミ・ソ・ド）</summary>
    public static IReadOnlyList<int> SynthPhrase { get; } = new[] { 60, 64, 67, 72 };

    /// <summary>キットの試聴フレーズ（パッド1～4。パッド1 は C2=36）</summary>
    public static IReadOnlyList<int> KitPhrase { get; } = new[] { 36, 37, 38, 39 };

    private readonly IAudioOutput _output;
    private readonly ISynthesizerFactory _instruments;
    private readonly IAudioFileOpener _opener;
    private IDisposable? _handle;
    private IDisposable? _owner;

    /// <summary>作成する。</summary>
    public AssetPreviewer(IAudioOutput output, ISynthesizerFactory instruments, IAudioFileOpener opener)
    {
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _instruments = instruments ?? throw new ArgumentNullException(nameof(instruments));
        _opener = opener ?? throw new ArgumentNullException(nameof(opener));
    }

    /// <summary>鳴らす先（共通ミキサー）</summary>
    public IAudioOutput Output => _output;

    /// <summary>試聴できる素材か。</summary>
    public static bool CanPreview(AssetKind kind, string? filePath, string? previewPreset) =>
        AssetKinds.IsAudio(kind) ? filePath is not null : previewPreset is not null;

    /// <summary>試聴中の音があるか（鳴り終わっても、止めるか次を鳴らすまでは true）</summary>
    public bool HasSound => _handle is not null;

    /// <summary>音声ファイルを鳴らす。開けなければ例外を出す（前の音は止まる）。</summary>
    public void PlayFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Stop();
        OpenedAudio audio = _opener.Open(path);
        try
        {
            _handle = _output.AddSource(audio.Provider, "素材ブラウザの試聴");
            _owner = audio.Owner;
        }
        catch
        {
            audio.Owner.Dispose();
            throw;
        }
    }

    /// <summary>楽器でフレーズを鳴らす。</summary>
    /// <param name="presetName">音色名（ISynthesizerFactory.Create に渡す）</param>
    /// <param name="notes">鳴らすノート</param>
    public void PlayInstrument(string presetName, IReadOnlyList<int> notes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(presetName);
        ArgumentNullException.ThrowIfNull(notes);
        Stop();
        ISynthesizer synth = _instruments.Create(presetName);
        try
        {
            _handle = _output.AddSource(new PhraseSampleProvider(synth, notes), "素材ブラウザの試聴");
            _owner = synth;
        }
        catch
        {
            synth.Dispose();
            throw;
        }
    }

    /// <summary>止める（鳴っていなければ何もしない）。</summary>
    public void Stop()
    {
        // 先にミキサーから外してから、ファイル・楽器を片付ける
        _handle?.Dispose();
        _handle = null;
        _owner?.Dispose();
        _owner = null;
    }

    /// <inheritdoc />
    public void Dispose() => Stop();
}
