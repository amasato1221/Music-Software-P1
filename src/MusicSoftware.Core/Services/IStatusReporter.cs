namespace MusicSoftware.Core.Services;

/// <summary>ステータスバーへのメッセージ表示。</summary>
public interface IStatusReporter
{
    /// <summary>メッセージを表示する（一定時間で消える）。</summary>
    void Report(string message);
}
