namespace MusicSoftware.Audio.Platform;

/// <summary>OS のメディア操作（キーボードのメディアキー・音量の表示・タスクバーのボタン・「再生中」）から届く命令</summary>
public enum MediaCommand
{
    /// <summary>再生／一時停止の切り替え</summary>
    PlayPause,

    /// <summary>再生</summary>
    Play,

    /// <summary>一時停止</summary>
    Pause,

    /// <summary>次の曲</summary>
    Next,

    /// <summary>前の曲</summary>
    Previous,

    /// <summary>停止</summary>
    Stop,
}

/// <summary>OS に知らせる再生中の曲。</summary>
/// <param name="Title">曲名</param>
/// <param name="Artist">アーティスト（なければ空）</param>
/// <param name="Album">アルバム（なければ空）</param>
/// <param name="Cover">ジャケット画像のデータ（なければ null）</param>
/// <param name="IsPlaying">再生中か（false なら一時停止か停止）</param>
/// <param name="HasTrack">曲を読み込んでいるか（false なら OS の表示を消す）</param>
public sealed record NowPlayingInfo(string Title, string Artist, string Album, byte[]? Cover, bool IsPlaying, bool HasTrack)
{
    /// <summary>曲なし</summary>
    public static NowPlayingInfo Empty { get; } = new(string.Empty, string.Empty, string.Empty, null, false, false);
}

/// <summary>
/// OS のメディア操作の窓口（Windows はメディアキー・音量の表示・タスクバーのボタン、Mac はメディアキー・コントロールセンターの「再生中」）。
/// プレイヤーが再生中の曲を <see cref="Update"/> で知らせ、OS で押された操作を <see cref="CommandReceived"/> で受け取る。
/// <see cref="CommandReceived"/> は UI スレッド以外から届くことがある。
/// </summary>
public interface IMediaSession
{
    /// <summary>OS で操作が押された</summary>
    event EventHandler<MediaCommand>? CommandReceived;

    /// <summary>再生中の曲と状態を OS に知らせる（UI スレッドから呼ぶ）。</summary>
    void Update(NowPlayingInfo info);
}

/// <summary>使えない OS（または初期化に失敗したとき）の窓口。何もしない。</summary>
public sealed class UnsupportedMediaSession : IMediaSession
{
    private UnsupportedMediaSession()
    {
    }

    /// <summary>唯一のインスタンス</summary>
    public static UnsupportedMediaSession Instance { get; } = new();

    /// <inheritdoc />
    public event EventHandler<MediaCommand>? CommandReceived
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public void Update(NowPlayingInfo info)
    {
    }
}

/// <summary>
/// いくつかの窓口をまとめる（Windows のメディア操作とタスクバーのボタンなど）。
/// どの窓口から届いた操作も <see cref="CommandReceived"/> で届き、<see cref="Update"/> はすべての窓口へ渡す。
/// 1つの窓口が失敗しても残りへは渡す（失敗は onError に渡す）。
/// </summary>
public sealed class CompositeMediaSession : IMediaSession
{
    private readonly IReadOnlyList<IMediaSession> _sessions;
    private readonly Action<Exception>? _onError;

    /// <summary>作成する。</summary>
    /// <param name="sessions">まとめる窓口</param>
    /// <param name="onError">Update の失敗を受け取る（null なら無視する）</param>
    public CompositeMediaSession(IEnumerable<IMediaSession> sessions, Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        _sessions = sessions.ToList();
        _onError = onError;
        foreach (IMediaSession session in _sessions)
        {
            session.CommandReceived += (_, command) => CommandReceived?.Invoke(this, command);
        }
    }

    /// <inheritdoc />
    public event EventHandler<MediaCommand>? CommandReceived;

    /// <inheritdoc />
    public void Update(NowPlayingInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        foreach (IMediaSession session in _sessions)
        {
            try
            {
                session.Update(info);
            }
            catch (Exception ex)
            {
                _onError?.Invoke(ex);
            }
        }
    }
}

/// <summary>
/// タスクバーのボタン（前の曲・再生／一時停止・次の曲）の見せ方。WPF 版のタスクバーのボタンが使う。
/// </summary>
/// <param name="ShowPause">真ん中のボタンを一時停止（⏸）にするか（false なら再生 ▶）</param>
/// <param name="CanSkip">前の曲・次の曲を押せるか</param>
public readonly record struct MediaButtonsState(bool ShowPause, bool CanSkip)
{
    /// <summary>真ん中のボタンの説明（ツールチップ）</summary>
    public string PlayPauseDescription => ShowPause ? "一時停止" : "再生";

    /// <summary>
    /// 再生中の曲から決める。再生中なら一時停止を見せる。曲を読み込んでいるときだけ前・次を押せる
    /// （再生は曲がなくても押せる。プレイリストの先頭から再生する）。
    /// </summary>
    public static MediaButtonsState From(NowPlayingInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return new MediaButtonsState(info.HasTrack && info.IsPlaying, info.HasTrack);
    }
}
