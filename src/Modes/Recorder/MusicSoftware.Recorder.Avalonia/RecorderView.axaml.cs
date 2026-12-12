using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using MusicSoftware.Recorder.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Recorder.Avalonia;

/// <summary>
/// 録音・エフェクト画面（M-04、Avalonia 版）。処理はすべて RecorderViewModel にある。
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

    /// <summary>「送る ▾」を押したとき。メニューを開く（テストからも呼ぶ）。</summary>
    internal ContextMenu? OpenSendMenu() =>
        DataContext is RecorderViewModel vm ? AudioSendUi.ShowSendMenu(SendButton, vm.CreateSendMenu()) : null;

    private void OnSendMenu(object? sender, RoutedEventArgs e) => OpenSendMenu();
}
