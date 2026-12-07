namespace MusicSoftware.Core.Logging;

/// <summary>ログ出力。</summary>
public interface IAppLogger
{
    /// <summary>情報</summary>
    void Info(string message);

    /// <summary>警告</summary>
    void Warn(string message, Exception? ex = null);

    /// <summary>エラー</summary>
    void Error(string message, Exception? ex = null);
}

/// <summary>何もしないログ（テストや初期化前に使う）。</summary>
public sealed class NullLogger : IAppLogger
{
    /// <summary>共有のインスタンス</summary>
    public static readonly NullLogger Instance = new();

    /// <inheritdoc />
    public void Info(string message)
    {
    }

    /// <inheritdoc />
    public void Warn(string message, Exception? ex = null)
    {
    }

    /// <inheritdoc />
    public void Error(string message, Exception? ex = null)
    {
    }
}
