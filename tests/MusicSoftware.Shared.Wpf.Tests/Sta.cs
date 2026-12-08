using System.Windows;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>WPF の部品を STA スレッドで動かすための手助け。</summary>
internal static class Sta
{
    private static readonly object Gate = new();

    /// <summary>STA スレッドで action を実行し、例外は呼び出し元へ投げ直す。</summary>
    public static void Run(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                // pack://application: を使えるようにする（アプリの外で WPF のリソースを読むため）
                lock (Gate)
                {
                    _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                }

                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("WPF のテストで例外が出ました。", error);
        }
    }
}
