using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Wpf.Controls;
using MusicSoftware.Shared.Wpf.Modes;

namespace MusicSoftware.Sequencer.Views;

/// <summary>
/// シーケンサーモードのロジックと画面を作る。App の ModeCatalog に登録済み。
/// </summary>
public sealed class SequencerModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public SequencerModeViewFactory(ModeContext context)
    {
        _status = context.Status;
        Module = SequencerMode.Create(context);
        if (Module.ViewModel is SequencerViewModel vm)
        {
            vm.Mp3Encoder = new PlatformMp3Encoder(context.Mp3Encoder);
            vm.AudioClips = new AudioClipLibrary(new PlatformAudioClipDecoder(context.AudioFiles));
        }
    }

    private readonly IStatusReporter _status;

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        SequencerViewModel vm => WithAudioDrop(new SequencerView(vm)),
        PlaceholderViewModel placeholder => new PlaceholderView(placeholder),
        _ => throw new InvalidOperationException("シーケンサーの画面がありません。"),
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
