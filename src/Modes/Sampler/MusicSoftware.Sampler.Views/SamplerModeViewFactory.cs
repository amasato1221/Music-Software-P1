using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Sampler.IO;
using MusicSoftware.Sampler.ViewModels;
using MusicSoftware.Shared.Wpf.Controls;
using MusicSoftware.Shared.Wpf.Modes;

namespace MusicSoftware.Sampler.Views;

/// <summary>
/// サンプラーモードのロジックと画面を作る。App の ModeCatalog に登録する。
/// Windows 用の音声ファイルの読み込み（MP3 など）をロジックへ渡す。
/// </summary>
public sealed class SamplerModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public SamplerModeViewFactory(ModeContext context)
    {
        Module = SamplerMode.Create(context, new PlatformSampleFileDecoder(context.AudioFiles));
        _status = context.Status;
    }

    private readonly IStatusReporter _status;

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        SamplerViewModel viewModel => WithAudioDrop(new SamplerView(viewModel)),
        _ => throw new InvalidOperationException("サンプラーの画面を作れません。"),
    };

    /// <summary>画面全体で音声ファイルのドロップを受け付ける（ほかのモードの一覧・エクスプローラーから。Issue #114）。</summary>
    private FrameworkElement WithAudioDrop(FrameworkElement view)
    {
        if (Module is IAudioImportTarget target)
        {
            AudioSendUi.AttachDropTarget(view, target, _status);
        }

        return view;
    }
}
