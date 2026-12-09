using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.ViewModels;
using MusicSoftware.Recorder.Views.Platform;
using MusicSoftware.Shared.Wpf.Modes;

namespace MusicSoftware.Recorder.Views;

/// <summary>
/// 録音・エフェクトモードのロジックと画面を作る。App の ModeCatalog に登録済み。
/// Windows 用のごみ箱・MP3 変換・各種形式の読み込みをロジックへ渡す。
/// </summary>
public sealed class RecorderModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public RecorderModeViewFactory(ModeContext context)
    {
        Module = RecorderMode.Create(context, WindowsRecorderPlatform.Create(context.Vst3Host));
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        RecorderViewModel viewModel => new RecorderView { DataContext = viewModel },
        PlaceholderViewModel placeholder => new PlaceholderView(placeholder),
        _ => throw new InvalidOperationException("録音・エフェクトの画面を作れません。"),
    };
}
