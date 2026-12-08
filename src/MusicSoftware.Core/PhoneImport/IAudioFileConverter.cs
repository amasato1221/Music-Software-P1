namespace MusicSoftware.Core.PhoneImport;

/// <summary>音声ファイルを WAV へ変換する（Windows では Media Foundation を使う）。</summary>
public interface IAudioFileConverter
{
    /// <summary>source を WAV に変換して destination に書き出す。失敗したら例外。</summary>
    void ConvertToWav(string source, string destination);
}
