using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.ViewModels;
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
        Module = SequencerMode.Create(context);
        if (Module.ViewModel is SequencerViewModel vm)
        {
            vm.Mp3Encoder = new PlatformMp3Encoder(context.Mp3Encoder);
            vm.AudioClips = new AudioClipLibrary(new PlatformAudioClipDecoder(context.AudioFiles));
        }
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        SequencerViewModel vm => new SequencerView(vm),
        PlaceholderViewModel placeholder => new PlaceholderView(placeholder),
        _ => throw new InvalidOperationException("シーケンサーの画面がありません。"),
    };
}
