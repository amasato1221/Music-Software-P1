using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using MusicSoftware.Audio.Platform;

namespace MusicSoftware.App.Views;

/// <summary>
/// タスクバーのアイコンにマウスを乗せたときの小さな画面に出す「前の曲・再生／一時停止・次の曲」のボタン（Issue #172）。
/// プレイヤーへはメディア操作の窓口（<see cref="IMediaSession"/>）として渡し、押されたボタンを命令として届ける。
/// </summary>
internal sealed class TaskbarMediaButtons : IMediaSession
{
    private static readonly ImageSource PreviousIcon = Icon("M2,2 L4,2 L4,14 L2,14 Z M14,2 L14,14 L5,8 Z");
    private static readonly ImageSource PlayIcon = Icon("M4,2 L14,8 L4,14 Z");
    private static readonly ImageSource PauseIcon = Icon("M3,2 L7,2 L7,14 L3,14 Z M9,2 L13,2 L13,14 L9,14 Z");
    private static readonly ImageSource NextIcon = Icon("M2,2 L11,8 L2,14 Z M12,2 L14,2 L14,14 L12,14 Z");

    private readonly ThumbButtonInfo _previous;
    private readonly ThumbButtonInfo _playPause;
    private readonly ThumbButtonInfo _next;
    private NowPlayingInfo _last = NowPlayingInfo.Empty;

    /// <summary>作る（UI スレッドで）。</summary>
    public TaskbarMediaButtons()
    {
        _previous = Button(PreviousIcon, "前の曲", MediaCommand.Previous);
        _playPause = Button(PlayIcon, "再生", MediaCommand.PlayPause);
        _next = Button(NextIcon, "次の曲", MediaCommand.Next);
        Apply(_last);
    }

    /// <inheritdoc />
    public event EventHandler<MediaCommand>? CommandReceived;

    /// <summary>メイン画面のタスクバーのアイコンにボタンを付ける。</summary>
    public void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.TaskbarItemInfo ??= new TaskbarItemInfo();
        window.TaskbarItemInfo.ThumbButtonInfos.Add(_previous);
        window.TaskbarItemInfo.ThumbButtonInfos.Add(_playPause);
        window.TaskbarItemInfo.ThumbButtonInfos.Add(_next);
    }

    /// <inheritdoc />
    public void Update(NowPlayingInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        _last = info;
        Apply(info);
    }

    private static ImageSource Icon(string path)
    {
        // 明るいタスクバーでも暗いタスクバーでも見えるよう、白で塗って灰色のふちを付ける
        var drawing = new GeometryDrawing(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(0x40, 0x40, 0x40)), 1), Geometry.Parse(path));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private ThumbButtonInfo Button(ImageSource icon, string description, MediaCommand command)
    {
        var button = new ThumbButtonInfo { ImageSource = icon, Description = description, DismissWhenClicked = false };
        button.Click += (_, _) => CommandReceived?.Invoke(this, command);
        return button;
    }

    private void Apply(NowPlayingInfo info)
    {
        MediaButtonsState state = MediaButtonsState.From(info);
        _playPause.ImageSource = state.ShowPause ? PauseIcon : PlayIcon;
        _playPause.Description = state.PlayPauseDescription;
        _previous.IsEnabled = state.CanSkip;
        _next.IsEnabled = state.CanSkip;
    }
}
