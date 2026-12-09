using MusicSoftware.Audio.Platform;

namespace MusicSoftware.Sequencer.Export;

/// <summary>OS ごとの MP3 変換（<see cref="IMp3FileEncoder"/>）を使う。</summary>
public sealed class PlatformMp3Encoder : IMp3Encoder
{
    private readonly IMp3FileEncoder _encoder;

    /// <summary>作成する。</summary>
    public PlatformMp3Encoder(IMp3FileEncoder encoder)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
    }

    /// <inheritdoc />
    public bool IsAvailable => _encoder.IsAvailable;

    /// <inheritdoc />
    public void Encode(string wavPath, string mp3Path, int bitrateKbps) => _encoder.Encode(wavPath, mp3Path, bitrateKbps);
}
