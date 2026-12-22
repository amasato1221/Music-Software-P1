namespace MusicSoftware.Core.FileOpen;

/// <summary>
/// ダブルクリック・起動引数で渡されたファイルを開くモードの窓口。
/// モード（IModeModule）がこのインターフェースも実装すると、シェルが自動でファイルの開き先としてつなぐ。
/// UI スレッドから呼ばれる。
/// </summary>
public interface IFileOpenTarget
{
    /// <summary>開いたあとに切り替えるモードID</summary>
    string ModeId { get; }

    /// <summary>このモードで開く種類のファイルか（拡張子で判定する）。</summary>
    bool CanOpenFile(string path);

    /// <summary>
    /// ファイルを開く。開けたら true。開けなかったとき・利用者が取り消したときはモード側でメッセージを出して false を返す。
    /// </summary>
    /// <param name="paths"><see cref="CanOpenFile"/> が true のファイル（1つ以上）</param>
    bool OpenFiles(IReadOnlyList<string> paths);
}

/// <summary>
/// 開くモードが指定されたとき（起動引数の「--mode &lt;モードID&gt;」）だけファイルの開き先になるモード。
/// ダブルクリックやモードの指定のない起動引数では選ばれない（たとえば WAV のダブルクリックは今どおりプレイヤーで開く）。
/// </summary>
public interface IRequestedFileOpenTarget : IFileOpenTarget
{
}
