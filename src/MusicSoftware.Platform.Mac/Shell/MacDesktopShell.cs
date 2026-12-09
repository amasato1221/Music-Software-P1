using MusicSoftware.Core.Platform;
using MusicSoftware.Platform.Mac.Files;
using MusicSoftware.Platform.Mac.Native;

namespace MusicSoftware.Platform.Mac.Shell;

/// <summary>Mac の Finder とごみ箱を使う。</summary>
public sealed class MacDesktopShell : IDesktopShell
{
    /// <summary>open コマンドの場所</summary>
    public const string OpenCommandPath = "/usr/bin/open";

    private readonly ICommandRunner _runner;

    /// <summary>作成する。</summary>
    public MacDesktopShell(ICommandRunner runner)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    /// <summary>
    /// open コマンドの引数を作る。ファイルは -R（Finder で選んだ状態にする）、フォルダはそのまま開く。
    /// </summary>
    /// <param name="path">ファイルまたはフォルダ</param>
    /// <param name="isFile">ファイルか</param>
    public static IReadOnlyList<string> BuildOpenArguments(string path, bool isFile) =>
        isFile ? new[] { "-R", path } : new[] { path };

    /// <inheritdoc />
    public void Reveal(string path) => _runner.Run(OpenCommandPath, BuildOpenArguments(path, File.Exists(path)));

    /// <inheritdoc />
    public void MoveToTrash(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("ファイルが見つかりません。", path);
        }

        if (!TrashWithFileManager(Path.GetFullPath(path)))
        {
            throw new IOException("ごみ箱へ移動できませんでした。");
        }
    }

    /// <summary>
    /// Foundation の NSFileManager でごみ箱へ移す（Finder と同じく「戻す」ができる。追加の許可は要らない）。
    /// </summary>
    private static bool TrashWithFileManager(string fullPath)
    {
        IntPtr pool = ObjectiveC.AutoreleasePoolPush();
        try
        {
            IntPtr manager = ObjectiveC.Send(ObjectiveC.GetClass("NSFileManager"), ObjectiveC.Selector("defaultManager"));
            IntPtr url = ObjectiveC.Send(ObjectiveC.GetClass("NSURL"), ObjectiveC.Selector("fileURLWithPath:"), ObjectiveC.NSString(fullPath));
            return ObjectiveC.SendBool(manager, ObjectiveC.Selector("trashItemAtURL:resultingItemURL:error:"), url, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            ObjectiveC.AutoreleasePoolPop(pool);
        }
    }
}
