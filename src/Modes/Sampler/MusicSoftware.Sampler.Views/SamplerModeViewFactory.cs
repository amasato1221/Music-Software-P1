using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.ViewModels;
using MusicSoftware.Sampler.IO;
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
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        SamplerViewModel viewModel => new SamplerView(viewModel),
        _ => throw new InvalidOperationException("サンプラーの画面を作れません。"),
    };
}
