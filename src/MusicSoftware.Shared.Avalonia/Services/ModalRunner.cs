using Avalonia.Threading;

namespace MusicSoftware.Shared.Avalonia.Services;

/// <summary>
/// Avalonia のダイアログ（非同期）を、終わるまで待つ形（同期）で使う。
/// モードの約束事（IDialogService）は WPF に合わせて同期のため、画面のスレッドで入れ子の処理ループを回して待つ。
/// </summary>
public static class ModalRunner
{
    /// <summary>
    /// 処理を始め、終わるまで画面の処理を回しながら待って結果を返す。
    /// 画面のスレッド以外から呼んだときは、画面のスレッドで実行して終わるまで待つ。
    /// </summary>
    public static T Run<T>(Func<Task<T>> start)
    {
        ArgumentNullException.ThrowIfNull(start);
        Dispatcher dispatcher = Dispatcher.UIThread;
        if (!dispatcher.CheckAccess())
        {
            return dispatcher.InvokeAsync(start).GetAwaiter().GetResult();
        }

        Task<T> task = start();
        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            dispatcher.PushFrame(frame);
        }

        return task.GetAwaiter().GetResult();
    }
}
