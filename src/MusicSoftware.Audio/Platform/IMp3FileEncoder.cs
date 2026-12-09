namespace MusicSoftware.Audio.Platform;

/// <summary>WAV ファイルを MP3 ファイルに変換する（OS の機能を使うため OS ごとに実装する）。</summary>
public interface IMp3FileEncoder
{
    /// <summary>この環境で MP3 に変換できるか</summary>
    bool IsAvailable { get; }

    /// <summary>変換する。</summary>
    /// <param name="wavPath">元の WAV ファイル</param>
    /// <param name="mp3Path">作る MP3 ファイル</param>
    /// <param name="bitrateKbps">ビットレート（kbps）</param>
    void Encode(string wavPath, string mp3Path, int bitrateKbps);
}

/// <summary>MP3 に変換できない環境（Mac・自動テスト）の実装。</summary>
public sealed class UnsupportedMp3FileEncoder : IMp3FileEncoder
{
    /// <summary>共通のインスタンス</summary>
    public static UnsupportedMp3FileEncoder Instance { get; } = new();

    private UnsupportedMp3FileEncoder()
    {
    }

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public void Encode(string wavPath, string mp3Path, int bitrateKbps) =>
        throw new NotSupportedException("この環境では MP3 に変換できません。");
}
