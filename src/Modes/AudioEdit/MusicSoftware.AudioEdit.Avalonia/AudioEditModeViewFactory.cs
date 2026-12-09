using Avalonia.Controls;
using MusicSoftware.Audio.Modes;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.AudioEdit.Avalonia;

/// <summary>
/// オーディオ編集モードのロジックと Avalonia 版の画面を作る（WPF 版の AudioEditModeViewFactory と同じ役割）。
/// 音声ファイルの読み込み（MP3 など）は ModeContext の OS ごとの実装をロジックへ渡す。
/// </summary>
public sealed class AudioEditModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public AudioEditModeViewFactory(ModeContext context)
        : this(AudioEditMode.Create(context, new PlatformAudioClipDecoder(context.AudioFiles)))
    {
    }

    /// <summary>作成済みのモードから作る（テスト用）。</summary>
    internal AudioEditModeViewFactory(IModeModule module)
    {
        Module = module ?? throw new ArgumentNullException(nameof(module));
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control CreateView() => Module.ViewModel switch
    {
        AudioEditViewModel viewModel => new AudioEditView(viewModel),
        _ => throw new InvalidOperationException("オーディオ編集の画面を作れません。"),
    };
}
