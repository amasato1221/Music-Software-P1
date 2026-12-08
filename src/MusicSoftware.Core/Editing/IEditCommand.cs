namespace MusicSoftware.Core.Editing;

/// <summary>元に戻せる操作。全モード共通（ミキサー・オートメーション・エフェクトも同じ形で積む）。</summary>
public interface IEditCommand
{
    /// <summary>操作の名前（「ノートの追加」「テンポの変更」など。メニューと履歴一覧に出る）</summary>
    string Name { get; }

    /// <summary>実行する（やり直しでも呼ばれる）。</summary>
    void Execute();

    /// <summary>元に戻す。</summary>
    void Undo();
}

/// <summary>
/// 直後の同じ種類の操作と1つにまとめられる操作（つまみ・フェーダーのドラッグなど）。
/// <see cref="UndoHistory"/> は、前の操作から <see cref="UndoHistory.MergeWindow"/> 以内に積まれた操作に限ってまとめる。
/// </summary>
public interface IMergeableEditCommand : IEditCommand
{
    /// <summary>
    /// <paramref name="next"/> を自分に取り込めるなら取り込んで true を返す。
    /// 取り込んだ後の自分は「自分の変更前 → next の変更後」を表す。
    /// </summary>
    bool TryMerge(IEditCommand next);
}
