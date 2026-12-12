using Avalonia.Controls;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.Sequencer.Avalonia;

/// <summary>
/// シーケンサーモードのロジックと画面を作る（Avalonia 版。WPF 版の SequencerModeViewFactory と同じ役割）。
/// App.Avalonia の ModeCatalog に登録する。
/// </summary>
public sealed class SequencerModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public SequencerModeViewFactory(ModeContext context)
        : this(SequencerMode.Create(context), context)
    {
    }

    /// <summary>作ったロジックを使って作成する（テスト用）。</summary>
    internal SequencerModeViewFactory(IModeModule module, ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(context);
        Module = module;
        _context = context;
        if (Module.ViewModel is SequencerViewModel vm)
        {
            // MP3 の書き出し（Mac は作れないので「使えない」扱いになる）と、音声トラックの読み込みは OS ごとの部品を使う
            vm.Mp3Encoder = new PlatformMp3Encoder(context.Mp3Encoder);
            vm.AudioClips = new AudioClipLibrary(new PlatformAudioClipDecoder(context.AudioFiles));
        }
    }

    private readonly ModeContext _context;

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control CreateView() => Module.ViewModel switch
    {
        SequencerViewModel vm => WithAudioDrop(new SequencerView(vm) { Dialogs = _context.Dialogs, Shell = _context.DesktopShell }),
        PlaceholderViewModel placeholder => new PlaceholderView(placeholder),
        _ => throw new InvalidOperationException("シーケンサーの画面がありません。"),
    };

    /// <summary>画面全体で音声ファイルのドロップを受け付ける（ほかのモードの一覧・Finder から。Issue #114）。</summary>
    private Control WithAudioDrop(Control view)
    {
        if (Module is IAudioImportTarget target)
        {
            AudioSendUi.AttachDropTarget(view, target, _context.Status);
        }

        return view;
    }
}
