namespace MusicSoftware.Core.Modes;

/// <summary>「ファイル」メニューとキー割り当て（Ctrl+N / Ctrl+O / Ctrl+S / Ctrl+Shift+S）から表示中のモードへ渡す操作。</summary>
public enum FileCommand
{
    /// <summary>新規</summary>
    New,

    /// <summary>開く</summary>
    Open,

    /// <summary>保存（上書き）</summary>
    Save,

    /// <summary>名前を付けて保存</summary>
    SaveAs,

    /// <summary>書き出し</summary>
    Export,
}

/// <summary>
/// ファイル操作に対応したモード。<see cref="IModeModule"/> と一緒に実装すると、
/// シェルが「ファイル」メニューの新規・開く・保存・名前を付けて保存・書き出しと Ctrl+N/O/S を表示中のモードへつなぎ、
/// 「最近使ったファイル」に記録する。対応していない操作はメニューで灰色になる。
/// </summary>
public interface IFileCommandMode
{
    /// <summary>
    /// 開いたり保存したりしたファイル（引数はフルパス）。シェルが「最近使ったファイル」に記録する。
    /// 画面のスレッドで発生させる。
    /// </summary>
    event EventHandler<string>? FileUsed;

    /// <summary>メニューに添えるこのモードでの操作の名前（例：「曲を追加」）。対応していない操作は null。</summary>
    string? FileCommandName(FileCommand command);

    /// <summary>今その操作をできるか（対応していても、録音中などで一時的にできないときは false）。</summary>
    bool CanExecuteFileCommand(FileCommand command);

    /// <summary>操作を行う（ファイルを選ぶ画面などはモードが出す）。</summary>
    void ExecuteFileCommand(FileCommand command);

    /// <summary>「最近使ったファイル」から選ばれたファイルを開く。開けたら true（このときも <see cref="FileUsed"/> を発生させる）。</summary>
    bool OpenRecentFile(string path);
}
