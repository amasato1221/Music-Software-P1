using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Wpf.Modes;

namespace MusicSoftware.AudioEdit.Views;

/// <summary>
/// オーディオ編集モードのロジックと画面を作る。App の ModeCatalog に登録する。
/// Windows 用の音声ファイルの読み込み（MP3 など）をロジックへ渡す。
/// </summary>
public sealed class AudioEditModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public AudioEditModeViewFactory(ModeContext context)
    {
        Module = AudioEditMode.Create(context, new PlatformAudioClipDecoder(context.AudioFiles));
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        AudioEditViewModel viewModel => new AudioEditView(viewModel),
        _ => throw new InvalidOperationException("オーディオ編集の画面を作れません。"),
    };
}
