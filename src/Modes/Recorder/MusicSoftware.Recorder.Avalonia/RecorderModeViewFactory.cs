using Avalonia.Controls;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Recorder.ViewModels;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.Recorder.Avalonia;

/// <summary>
/// 録音・エフェクトモードのロジックと Avalonia 版の画面を作る（WPF 版の RecorderModeViewFactory と同じ役割）。
/// ごみ箱・MP3 変換・各種形式の読み込みは ModeContext の OS ごとの実装をロジックへ渡す。
/// VST3 は Mac では使えないため、ロジック側の IsVst3Available が false になり、画面の欄は灰色で理由を添えて出る。
/// </summary>
public sealed class RecorderModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public RecorderModeViewFactory(ModeContext context)
        : this(RecorderMode.Create(context, PlatformAdapters.CreateRecorderPlatform(context)))
    {
    }

    /// <summary>作成済みのモードから作る（テスト用）。</summary>
    internal RecorderModeViewFactory(IModeModule module)
    {
        Module = module ?? throw new ArgumentNullException(nameof(module));
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control CreateView() => Module.ViewModel switch
    {
        RecorderViewModel viewModel => new RecorderView { DataContext = viewModel },
        PlaceholderViewModel placeholder => new PlaceholderView(placeholder),
        _ => throw new InvalidOperationException("録音・エフェクトの画面を作れません。"),
    };
}
