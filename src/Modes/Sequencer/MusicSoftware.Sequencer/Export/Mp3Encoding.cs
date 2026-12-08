namespace MusicSoftware.Sequencer.Export;

/// <summary>WAV を MP3 に変換する（Windows の Media Foundation を使う実装は画面側にある）。</summary>
public interface IMp3Encoder
{
    /// <summary>この環境で使えるか</summary>
    bool IsAvailable { get; }

    /// <summary>16bit の WAV を MP3 に変換して保存する。</summary>
    void Encode(string wavPath, string mp3Path, int bitrateKbps);
}

/// <summary>MP3 に変換できない環境の実装（テストと、Windows 以外の既定値）。</summary>
public sealed class UnsupportedMp3Encoder : IMp3Encoder
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public void Encode(string wavPath, string mp3Path, int bitrateKbps) =>
        throw new NotSupportedException("この環境では MP3 に変換できません。");
}
