using Avalonia.Controls;
using MusicSoftware.Audio.Modes;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Shared.Avalonia.Controls;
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
        : this(AudioEditMode.Create(context, new PlatformAudioClipDecoder(context.AudioFiles)), context.Status)
    {
    }

    /// <summary>作成済みのモードから作る（テスト用）。</summary>
    internal AudioEditModeViewFactory(IModeModule module, IStatusReporter? status = null)
    {
        Module = module ?? throw new ArgumentNullException(nameof(module));
        _status = status;
    }

    private readonly IStatusReporter? _status;

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control CreateView() => Module.ViewModel switch
    {
        AudioEditViewModel viewModel => WithAudioDrop(new AudioEditView(viewModel)),
        _ => throw new InvalidOperationException("オーディオ編集の画面を作れません。"),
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
