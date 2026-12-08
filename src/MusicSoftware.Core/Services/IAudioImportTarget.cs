namespace MusicSoftware.Core.Services;

/// <summary>
/// ほかの場所（スマホからの取り込みなど）から届いた音声ファイルを受け入れるモードの窓口。
/// モード（IModeModule）がこのインターフェースも実装すると、シェルが自動で取り込み先としてつなぐ。
/// UI スレッドから呼ばれる。
/// </summary>
public interface IAudioImportTarget
{
    /// <summary>音声ファイルを受け入れる。</summary>
    /// <param name="filePaths">受け入れるファイル（WAV または MP3）</param>
    void ImportAudioFiles(IReadOnlyList<string> filePaths);
}
