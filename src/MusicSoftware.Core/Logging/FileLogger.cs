using System.Globalization;
using System.Text;
using MusicSoftware.Core.Util;

namespace MusicSoftware.Core.Logging;

/// <summary>
/// 日付ごとのファイルにログを書く（yyyyMMdd.log）。古いログは保持日数を過ぎたら消す。
/// ログの書き込みに失敗してもアプリは止めない。
/// </summary>
public sealed class FileLogger : IAppLogger
{
    private readonly string _directory;
    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private readonly IFileOperations _files;

    /// <summary>作成する。</summary>
    /// <param name="directory">ログを置くフォルダ</param>
    /// <param name="retentionDays">保持日数</param>
    /// <param name="time">現在時刻の取得（テスト用に差し替え可能）</param>
    public FileLogger(string directory, int retentionDays = 7, TimeProvider? time = null)
        : this(directory, retentionDays, time, FileOperations.Instance)
    {
    }

    /// <summary>ファイル操作を差し替えて作成する（テスト用）。</summary>
    internal FileLogger(string directory, int retentionDays, TimeProvider? time, IFileOperations files)
    {
        _files = files;
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException("フォルダが空です。", nameof(directory));
        }

        _directory = directory;
        _time = time ?? TimeProvider.System;
        _files.CreateDirectory(directory);
        DeleteOldFiles(retentionDays);
    }

    /// <summary>今日のログファイルのパス</summary>
    public string CurrentFilePath => Path.Combine(_directory, _time.GetLocalNow().ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");

    /// <inheritdoc />
    public void Info(string message) => Write("INFO", message, null);

    /// <inheritdoc />
    public void Warn(string message, Exception? ex = null) => Write("WARN", message, ex);

    /// <inheritdoc />
    public void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private void Write(string level, string message, Exception? ex)
    {
        var sb = new StringBuilder();
        sb.Append(_time.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
          .Append(" [").Append(level).Append("] ").Append(message);
        if (ex is not null)
        {
            sb.AppendLine().Append(ex);
        }

        sb.AppendLine();
        lock (_lock)
        {
            try
            {
                _files.AppendAllText(CurrentFilePath, sb.ToString());
            }
            catch (Exception writeError) when (writeError is IOException or UnauthorizedAccessException)
            {
                // ログが書けなくてもアプリは続行する
            }
        }
    }

    private void DeleteOldFiles(int retentionDays)
    {
        DateTime limit = _time.GetLocalNow().Date.AddDays(-retentionDays);
        foreach (string file in _files.EnumerateFiles(_directory, "*.log"))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (DateTime.TryParseExact(name, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date) && date < limit)
            {
                try
                {
                    _files.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 使用中などで消せない場合は次回に回す
                }
            }
        }
    }
}
