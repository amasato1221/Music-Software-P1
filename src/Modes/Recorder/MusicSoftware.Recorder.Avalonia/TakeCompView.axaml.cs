using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Avalonia;

/// <summary>テイク録音（ループ録音・コンピング）の画面（Avalonia 版）。処理はすべて TakeCompViewModel にある。</summary>
public partial class TakeCompView : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private bool _attached;

    /// <summary>作成する。</summary>
    public TakeCompView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => OnTick();
    }

    /// <summary>録音位置・試聴位置の更新が動いているか（表示中で、画面に置かれている間だけ動かす）。</summary>
    public bool IsTimerRunning => _timer.IsEnabled;

    /// <summary>タイマー1回分の処理（録音位置・試聴位置を進める）。</summary>
    internal void OnTick() => (DataContext as TakeCompViewModel)?.Tick();

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        UpdateTimer();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        UpdateTimer();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
        {
            UpdateTimer();
        }
    }

    /// <summary>表示中かつ画面に置かれているときだけタイマーを動かす。</summary>
    private void UpdateTimer()
    {
        if (_attached && IsVisible)
        {
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    /// <summary>一覧のダブルクリックでテイクフォルダを開く（押せるときだけ）。</summary>
    internal void OnFolderDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is TakeCompViewModel vm && vm.OpenFolderCommand.CanExecute(null))
        {
            vm.OpenFolderCommand.Execute(null);
        }
    }
}
