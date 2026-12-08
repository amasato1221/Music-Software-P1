using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Views;

/// <summary>テイク録音（ループ録音・コンピング）の画面。処理はすべて TakeCompViewModel にある。</summary>
public partial class TakeCompView : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };

    /// <summary>作成する。</summary>
    public TakeCompView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => (DataContext as TakeCompViewModel)?.Tick();

        // 表示中だけ録音位置・試聴位置を更新する
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue)
            {
                _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    private void OnFolderDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is TakeCompViewModel vm && vm.OpenFolderCommand.CanExecute(null))
        {
            vm.OpenFolderCommand.Execute(null);
        }
    }
}
