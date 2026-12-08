using System.IO;
using System.Diagnostics;

namespace MusicSoftware.Player.Views.Devices;

/// <summary>エクスプローラーで開く。</summary>
public static class ExplorerLauncher
{
    /// <summary>フォルダならそれを、ファイルならそのファイルを選んだ状態で開く。</summary>
    public static void Open(string path)
    {
        // explorer は「/select,"パス"」の形でないと空白を含むパスを読めないため、引数は自分で組み立てる
        string arguments = File.Exists(path) ? $"/select,\"{path}\"" : $"\"{path}\"";
        var info = new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = false };

        using Process? _ = Process.Start(info);
    }
}
