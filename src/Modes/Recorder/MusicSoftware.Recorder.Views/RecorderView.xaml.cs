using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Recorder.ViewModels;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Recorder.Views;

/// <summary>
/// 録音・エフェクト画面（M-04）。処理はすべて RecorderViewModel にある。
/// ここでは録音一覧の「送る ▾」メニューとドラッグ（ほかのモードへ渡す）だけを扱う。
/// </summary>
public partial class RecorderView : UserControl
{
    /// <summary>作成する。</summary>
    public RecorderView()
    {
        InitializeComponent();
        AudioSendUi.AttachDragSource(RecordingList, item => (item as RecordingItemViewModel)?.FilePath);
    }

    private void OnSendMenu(object sender, RoutedEventArgs e)
    {
        if (DataContext is RecorderViewModel vm && sender is FrameworkElement button)
        {
            AudioSendUi.ShowSendMenu(button, vm.CreateSendMenu());
        }
    }
}
