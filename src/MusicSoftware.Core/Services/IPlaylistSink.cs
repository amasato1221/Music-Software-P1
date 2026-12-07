namespace MusicSoftware.Core.Services;

/// <summary>
/// プレイヤーのプレイリストへ曲を追加する窓口。
/// プレイヤーのモード（IModeModule）がこのインターフェースも実装すると、シェルが自動でつなぐ。
/// </summary>
public interface IPlaylistSink
{
    /// <summary>曲を追加する。</summary>
    /// <param name="filePaths">追加するファイル</param>
    /// <param name="playNow">追加した最初の曲をすぐ再生するか</param>
    void Enqueue(IEnumerable<string> filePaths, bool playNow);
}

/// <summary>
/// IPlaylistSink の中継。モードが作られる前に ModeContext へ渡し、プレイヤーができたら本物をつなぐ。
/// </summary>
public sealed class PlaylistSinkProxy : IPlaylistSink
{
    private readonly IStatusReporter _status;

    /// <summary>作成する。</summary>
    public PlaylistSinkProxy(IStatusReporter status)
    {
        _status = status ?? throw new ArgumentNullException(nameof(status));
    }

    /// <summary>本物の転送先（未設定なら null）</summary>
    public IPlaylistSink? Target { get; set; }

    /// <inheritdoc />
    public void Enqueue(IEnumerable<string> filePaths, bool playNow)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        if (Target is null)
        {
            _status.Report("プレイヤーはまだ使えません（準備中）");
            return;
        }

        Target.Enqueue(filePaths, playNow);
    }
}
