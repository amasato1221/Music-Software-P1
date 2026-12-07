using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Wpf.Modes;

namespace MusicSoftware.Recorder.Views;

/// <summary>
/// 録音・エフェクトモードのロジックと画面を作る。App の ModeCatalog に登録済み。
/// 録音・エフェクト担当は、画面ができたら CreateView が本物の画面を返すように変更する。
/// </summary>
public sealed class RecorderModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public RecorderModeViewFactory(ModeContext context)
    {
        Module = RecorderMode.Create(context);
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        PlaceholderViewModel placeholder => new PlaceholderView(placeholder),
        _ => throw new InvalidOperationException("録音・エフェクトの画面がまだありません。"),
    };
}
