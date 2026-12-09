using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MusicSoftware.Recorder.Avalonia;

/// <summary>録音・エフェクト画面（M-04、Avalonia 版）。処理はすべて RecorderViewModel にある。</summary>
public partial class RecorderView : UserControl
{
    /// <summary>作成する。</summary>
    public RecorderView()
    {
        InitializeComponent();
    }
}
