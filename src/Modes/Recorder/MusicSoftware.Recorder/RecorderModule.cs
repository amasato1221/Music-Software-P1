using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder;

/// <summary>録音・エフェクトモード（IModeModule の実装）。中身は RecorderViewModel に任せる。</summary>
public sealed class RecorderModule : IModeModule, IUndoableMode, IAudioImportTarget
{
    private readonly RecorderViewModel _viewModel;

    /// <summary>作成する。</summary>
    public RecorderModule(ModeContext context, RecorderPlatform platform)
    {
        _viewModel = new RecorderViewModel(context, platform);
    }

    /// <inheritdoc />
    public string Id => ModeIds.Recorder;

    /// <inheritdoc />
    public string DisplayName => RecorderMode.DisplayName;

    /// <inheritdoc />
    public string Description => RecorderMode.Description;

    /// <inheritdoc />
    public int Order => RecorderMode.Order;

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public object ViewModel => _viewModel;

    /// <inheritdoc />
    public UndoHistory History => _viewModel.History;

    /// <inheritdoc />
    public void OnActivated() => _viewModel.Activate();

    /// <inheritdoc />
    public void OnDeactivated() => _viewModel.Deactivate();

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => _viewModel.HandleKey(key);

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => _viewModel.CanCloseAsync();

    /// <inheritdoc />
    public void SaveState() => _viewModel.SaveState();

    /// <inheritdoc />
    public void ImportAudioFiles(IReadOnlyList<string> filePaths) => _viewModel.ImportFiles(filePaths);

    /// <inheritdoc />
    public void Dispose() => _viewModel.Dispose();
}
