using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>
/// 時間のかかる処理の進み具合をタスクバーのアイコンに出し、終わったらアプリが手前になければタスクバーのボタンを点滅させる
/// （Issue #181、詳細設計書 2.32）。点滅はアプリを手前にすると止まる。
/// </summary>
internal static class TaskbarTaskProgress
{
    // FlashWindowEx の指定（タスクバーのボタンだけを、手前に来るまで点滅させる）
    private const uint FlashTray = 0x00000002;
    private const uint FlashTimerNoForeground = 0x0000000C;

    /// <summary>メイン画面につなぐ。</summary>
    /// <param name="window">メイン画面</param>
    /// <param name="shell">シェル</param>
    public static void Attach(Window window, ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(shell);
        window.TaskbarItemInfo ??= new TaskbarItemInfo();
        Apply(window.TaskbarItemInfo, shell.TaskProgress);
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.TaskProgress))
            {
                Apply(window.TaskbarItemInfo, shell.TaskProgress);
            }
        };
        shell.AttentionRequested += (_, _) =>
        {
            if (!window.IsActive)
            {
                Flash(window);
            }
        };
    }

    /// <summary>まとめをタスクバーの表示にする。</summary>
    internal static void Apply(TaskbarItemInfo info, TaskProgressSummary summary)
    {
        info.ProgressState = StateOf(summary.State);
        info.ProgressValue = summary.State == TaskProgressState.Normal ? summary.Value : 0;
        info.Description = summary.Text;
    }

    /// <summary>出し方をタスクバーの種類にする。</summary>
    internal static TaskbarItemProgressState StateOf(TaskProgressState state) => state switch
    {
        TaskProgressState.Normal => TaskbarItemProgressState.Normal,
        TaskProgressState.Indeterminate => TaskbarItemProgressState.Indeterminate,
        _ => TaskbarItemProgressState.None,
    };

    private static void Flash(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Window = handle,
            Flags = FlashTray | FlashTimerNoForeground,
            Count = 0,
            Timeout = 0,
        };
        FlashWindowEx(ref info);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }
}
