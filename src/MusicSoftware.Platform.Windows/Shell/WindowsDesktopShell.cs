using System.Diagnostics;
using System.Runtime.InteropServices;
using MusicSoftware.Core.Platform;

namespace MusicSoftware.Platform.Windows.Shell;

/// <summary>Windows のエクスプローラーとごみ箱を使う。</summary>
public sealed class WindowsDesktopShell : IDesktopShell
{
    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    /// <inheritdoc />
    public void Reveal(string path)
    {
        var info = new ProcessStartInfo("explorer.exe", BuildExplorerArguments(path, File.Exists(path))) { UseShellExecute = false };
        using Process? _ = Process.Start(info);
    }

    /// <summary>
    /// エクスプローラーに渡す引数を作る。explorer は「/select,"パス"」の形でないと空白を含むパスを読めないため、自分で組み立てる。
    /// </summary>
    /// <param name="path">ファイルまたはフォルダ</param>
    /// <param name="isFile">ファイルか（ファイルなら選んだ状態で開く）</param>
    public static string BuildExplorerArguments(string path, bool isFile) =>
        isFile ? $"/select,\"{path}\"" : $"\"{path}\"";

    /// <inheritdoc />
    public void MoveToTrash(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("ファイルが見つかりません。", path);
        }

        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = Path.GetFullPath(path) + "\0\0",   // 二重の NUL で終わる一覧
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
        };
        int result = SHFileOperation(ref op);
        if (result != 0 || op.fAnyOperationsAborted)
        {
            throw new IOException($"ごみ箱へ移動できませんでした（コード {result}）。");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);
}
