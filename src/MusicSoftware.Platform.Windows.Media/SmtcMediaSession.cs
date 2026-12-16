using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace MusicSoftware.Platform.Windows.Media;

/// <summary>
/// Windows のメディア操作（SystemMediaTransportControls）。キーボードのメディアキー（再生／一時停止・次・前・停止）が効き、
/// 音量を変えたときの表示に曲名・アーティスト・ジャケット・操作ボタンが出る。
/// デスクトップアプリから使うため、音は流さない MediaPlayer の SystemMediaTransportControls を借りる（自動の操作は切る）。
/// </summary>
public sealed class SmtcMediaSession : IMediaSession, IDisposable
{
    private readonly MediaPlayer _player;
    private readonly SystemMediaTransportControls _controls;
    private readonly IAppLogger _logger;
    private byte[]? _shownCover;
    private bool _disposed;

    private SmtcMediaSession(IAppLogger logger)
    {
        _logger = logger;
        _player = new MediaPlayer();
        _player.CommandManager.IsEnabled = false;
        _controls = _player.SystemMediaTransportControls;
        _controls.IsPlayEnabled = true;
        _controls.IsPauseEnabled = true;
        _controls.IsNextEnabled = true;
        _controls.IsPreviousEnabled = true;
        _controls.IsStopEnabled = true;
        _controls.IsEnabled = false;
        _controls.ButtonPressed += OnButtonPressed;
    }

    /// <inheritdoc />
    public event EventHandler<MediaCommand>? CommandReceived;

    /// <summary>作る。使えない Windows（古い版など）では失敗をログに残して null を返す。</summary>
    public static SmtcMediaSession? TryCreate(IAppLogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        try
        {
            return new SmtcMediaSession(logger);
        }
        catch (Exception ex)
        {
            logger.Warn("Windows のメディア操作を使えません", ex);
            return null;
        }
    }

    /// <summary>押されたボタンをアプリの命令にする（対象外のボタンは null）。</summary>
    internal static MediaCommand? ToCommand(SystemMediaTransportControlsButton button) => button switch
    {
        SystemMediaTransportControlsButton.Play => MediaCommand.Play,
        SystemMediaTransportControlsButton.Pause => MediaCommand.Pause,
        SystemMediaTransportControlsButton.Next => MediaCommand.Next,
        SystemMediaTransportControlsButton.Previous => MediaCommand.Previous,
        SystemMediaTransportControlsButton.Stop => MediaCommand.Stop,
        _ => null,
    };

    /// <inheritdoc />
    public void Update(NowPlayingInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (_disposed)
        {
            return;
        }

        _controls.IsEnabled = info.HasTrack;
        if (!info.HasTrack)
        {
            _controls.PlaybackStatus = MediaPlaybackStatus.Closed;
            _controls.DisplayUpdater.ClearAll();
            _controls.DisplayUpdater.Update();
            _shownCover = null;
            return;
        }

        _controls.PlaybackStatus = info.IsPlaying ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused;
        SystemMediaTransportControlsDisplayUpdater display = _controls.DisplayUpdater;
        display.Type = MediaPlaybackType.Music;
        display.MusicProperties.Title = info.Title;
        display.MusicProperties.Artist = info.Artist;
        display.MusicProperties.AlbumTitle = info.Album;
        if (!ReferenceEquals(info.Cover, _shownCover))
        {
            // 同じ画像を何度も作り直さない（再生／一時停止のたびに呼ばれるため）
            display.Thumbnail = info.Cover is { Length: > 0 } cover
                ? RandomAccessStreamReference.CreateFromStream(new MemoryStream(cover).AsRandomAccessStream())
                : null;
            _shownCover = info.Cover;
        }

        display.Update();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _controls.ButtonPressed -= OnButtonPressed;
        _controls.IsEnabled = false;
        _player.Dispose();
    }

    private void OnButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        if (ToCommand(args.Button) is MediaCommand command)
        {
            try
            {
                CommandReceived?.Invoke(this, command);
            }
            catch (Exception ex)
            {
                _logger.Warn("メディアキーの操作に失敗しました", ex);
            }
        }
    }
}
