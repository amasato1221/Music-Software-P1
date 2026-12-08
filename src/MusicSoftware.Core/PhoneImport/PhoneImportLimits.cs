namespace MusicSoftware.Core.PhoneImport;

/// <summary>スマホからの取り込みの決まった値。</summary>
public static class PhoneImportLimits
{
    /// <summary>受け付けるポート番号（ショートカットに書くため固定）</summary>
    public const int Port = 48321;

    /// <summary>1ファイルの上限（500MB）</summary>
    public const long MaxFileBytes = 500L * 1024 * 1024;

    /// <summary>1回の送信の上限（1GB）</summary>
    public const long MaxRequestBytes = 1024L * 1024 * 1024;

    /// <summary>リクエストの先頭（ヘッダー）の上限</summary>
    public const int MaxHeaderBytes = 16 * 1024;

    /// <summary>同時に受け付ける接続の数</summary>
    public const int MaxConnections = 4;

    /// <summary>受け取り画面を開いてから自動で止めるまでの時間</summary>
    public static TimeSpan SessionLength { get; } = TimeSpan.FromMinutes(10);

    /// <summary>通信が途切れたとみなすまでの時間</summary>
    public static TimeSpan IdleTimeout { get; } = TimeSpan.FromSeconds(60);
}
