namespace MusicSoftware.Core.Update;

/// <summary>自動更新の状態</summary>
public enum UpdateState
{
    /// <summary>まだ確認していない</summary>
    Idle,

    /// <summary>自動確認がOFF</summary>
    Disabled,

    /// <summary>インストール版ではないため確認しない（開発中の実行など）</summary>
    NotInstalled,

    /// <summary>確認中</summary>
    Checking,

    /// <summary>最新版を使用中</summary>
    UpToDate,

    /// <summary>ダウンロード中</summary>
    Downloading,

    /// <summary>ダウンロード完了。再起動または終了時に適用</summary>
    ReadyToApply,

    /// <summary>適用のため再起動中</summary>
    Applying,

    /// <summary>失敗（ネットワークエラーなど）</summary>
    Failed,

    /// <summary>中断された</summary>
    Cancelled,
}
