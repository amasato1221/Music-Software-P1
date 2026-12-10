using System.Reflection;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Platform;

namespace MusicSoftware.App.Avalonia;

/// <summary>起動時に読むファイル（ログ・更新履歴）。WPF 版の App と同じ扱い。</summary>
internal static class AppFiles
{
    /// <summary>ログを作る。ログのフォルダが作れない場合でも起動は続ける（ログなし）。</summary>
    public static IAppLogger CreateLogger() => CreateLogger(AppPaths.Current.Logs);

    /// <summary>指定したフォルダにログを作る。作れなければログなし。</summary>
    public static IAppLogger CreateLogger(string folder)
    {
        try
        {
            return new FileLogger(folder);
        }
        catch (Exception)
        {
            return NullLogger.Instance;
        }
    }

    /// <summary>アプリに埋め込んだ CHANGELOG.md を読む。ない・読めなければ null。</summary>
    public static string? ReadEmbeddedChangelog(Assembly assembly, IAppLogger logger, string name = "CHANGELOG.md")
    {
        try
        {
            using Stream? stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
            {
                return null;
            }

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex)
        {
            logger.Warn("更新履歴を読めませんでした", ex);
            return null;
        }
    }

    /// <summary>今日のログを読む（書き込み中でも読めるように共有して開く）。ファイルのログでない・読めなければ null。</summary>
    public static string? ReadTodayLog(IAppLogger logger)
    {
        if (logger is not FileLogger fileLogger)
        {
            return null;
        }

        try
        {
            using var stream = new FileStream(fileLogger.CurrentFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
