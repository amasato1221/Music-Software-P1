namespace MusicSoftware.Core.Services;

/// <summary>音声スレッドなどから画面（UIスレッド）へ処理を渡す。</summary>
public interface IUiDispatcher
{
    /// <summary>UIスレッドで非同期に処理を実行する。</summary>
    void Post(Action action);

    /// <summary>今 UIスレッドで動いているかどうか。</summary>
    bool CheckAccess();
}
