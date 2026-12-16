using System.Globalization;

namespace MusicSoftware.Core.Logging;

/// <summary>ログのファイル（<see cref="FileLogger"/> が書く yyyyMMdd.log）を探して読む。</summary>
public static class LogFiles
{
    /// <summary>その日のログのファイルの場所</summary>
    public static string PathFor(string directory, DateOnly date) =>
        Path.Combine(directory, date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");

    /// <summary>
    /// ログを読む（書き込み中でも読めるように共有して開く）。ない・読めなければ null。
    /// </summary>
    public static string? ReadShared(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
