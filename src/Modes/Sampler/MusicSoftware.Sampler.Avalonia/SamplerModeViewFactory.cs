using Avalonia.Controls;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Sampler.Avalonia.Views;
using MusicSoftware.Sampler.IO;
using MusicSoftware.Sampler.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.Sampler.Avalonia;

/// <summary>
/// サンプラーモードのロジックと画面を作る（Avalonia 版）。App.Avalonia の ModeCatalog に登録する。
/// OS ごとの音声ファイルの読み込み（context.AudioFiles。Mac は afconvert 経由）をロジックへ渡す。
/// </summary>
public sealed class SamplerModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public SamplerModeViewFactory(ModeContext context)
        : this(CreateModule(context), context.Status)
    {
    }

    /// <summary>作ったモードを使って作成する（テスト用）。</summary>
    internal SamplerModeViewFactory(IModeModule module, IStatusReporter? status = null)
    {
        Module = module ?? throw new ArgumentNullException(nameof(module));
        _status = status;
    }

    private readonly IStatusReporter? _status;

    /// <inheritdoc />
    public IModeModule Module { get; }

    private static IModeModule CreateModule(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SamplerMode.Create(context, new PlatformSampleFileDecoder(context.AudioFiles));
    }

    /// <inheritdoc />
    public Control CreateView() => Module.ViewModel switch
    {
        SamplerViewModel viewModel => WithAudioDrop(new SamplerView(viewModel)),
        _ => throw new InvalidOperationException("サンプラーの画面を作れません。"),
    };

    /// <summary>画面全体で音声ファイルのドロップを受け付ける（ほかのモードの一覧・Finder から。Issue #114）。</summary>
    private Control WithAudioDrop(Control view)
    {
        if (Module is IAudioImportTarget target && _status is not null)
        {
            AudioSendUi.AttachDropTarget(view, target, _status);
        }

        return view;
    }
}
