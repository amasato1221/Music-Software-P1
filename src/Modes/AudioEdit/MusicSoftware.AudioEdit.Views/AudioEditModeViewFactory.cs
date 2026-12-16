using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Shared.Wpf.Controls;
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
        _status = context.Status;
    }

    private readonly IStatusReporter _status;

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        AudioEditViewModel viewModel => WithAudioDrop(new AudioEditView(viewModel)),
        _ => throw new InvalidOperationException("オーディオ編集の画面を作れません。"),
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
