using MusicSoftware.Player.Chords;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Services;

namespace MusicSoftware.Player.Views.Devices;

/// <summary>曲を最後まで読んでコードの並びを作る（裏のスレッドで動く）。</summary>
public sealed class ChordAnalyzer : IChordAnalyzer
{
    private readonly ChordRecognizer _recognizer = new(ChordVocabulary.Build());

    /// <inheritdoc />
    public ChordTimeline Analyze(string path, CancellationToken cancellationToken)
    {
        using IAudioDecoder decoder = AudioDecoders.Open(path);
        return ChordAnalysis.Analyze(decoder, _recognizer, cancellationToken);
    }
}
