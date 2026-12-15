using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Services;

namespace MusicSoftware.Player.Chords;

/// <summary>曲を最後まで読んでコードの並びを作る（裏のスレッドで動く）。</summary>
public sealed class DecoderChordAnalyzer : IChordAnalyzer
{
    private readonly ChordRecognizer _recognizer = new(ChordVocabulary.Build());
    private readonly Func<string, IAudioDecoder> _open;

    /// <summary>作成する。</summary>
    /// <param name="open">曲を開く関数</param>
    public DecoderChordAnalyzer(Func<string, IAudioDecoder> open)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
    }

    /// <inheritdoc />
    public ChordTimeline Analyze(string path, CancellationToken cancellationToken)
    {
        using IAudioDecoder decoder = _open(path);
        return ChordAnalysis.Analyze(decoder, _recognizer, cancellationToken);
    }
}
