using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.FileOpen;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Recorder.Library;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder;

/// <summary>
/// 録音・エフェクトモード（IModeModule の実装）。中身は RecorderViewModel に任せる。
/// 素材ブラウザにエフェクトのプリセットを知らせ、素材ブラウザからプリセットを読み込める。
/// 起動引数で「--mode recorder」と指定された WAV・MP3 を録音フォルダへ写して開く（DJ1 で録ったミックスを開くときなど）。
/// </summary>
public sealed class RecorderModule : IModeModule, IUndoableMode, IAssetProvider, IAssetLoadTarget, IAudioImportTarget, ISoundSourceMode, IRequestedFileOpenTarget
{
    private readonly RecorderViewModel _viewModel;

    /// <summary>作成する。</summary>
    public RecorderModule(ModeContext context, RecorderPlatform platform)
    {
        _viewModel = new RecorderViewModel(context, platform);
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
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
    public string AssetSourceName => RecorderMode.DisplayName;

    /// <inheritdoc />
    string IAssetLoadTarget.ModeId => ModeIds.Recorder;

    /// <inheritdoc />
    string IFileOpenTarget.ModeId => ModeIds.Recorder;

    /// <inheritdoc />
    public bool CanOpenFile(string path) =>
        !string.IsNullOrWhiteSpace(path) && RecordingLibrary.Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>録音フォルダへ写して一覧で選ぶ（写すのは裏で行い、終わったらステータスバーで知らせる）。</summary>
    public bool OpenFiles(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _ = _viewModel.OpenCopiesAsync(paths);
        return paths.Count > 0;
    }

    /// <inheritdoc />
    public IReadOnlyList<AssetReference> ListAssets() =>
        _viewModel.ListPresetNames().Select(n => new AssetReference(AssetKind.EffectPreset, n, null)).ToArray();

    /// <inheritdoc />
    public string? GetLoadLabel(AssetKind kind) => kind == AssetKind.EffectPreset ? "録音・エフェクトで使う" : null;

    /// <inheritdoc />
    public bool LoadAsset(AssetReference asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        return asset.Kind == AssetKind.EffectPreset && _viewModel.LoadPresetByName(asset.Name);
    }

    /// <inheritdoc />
    public void Dispose() => _viewModel.Dispose();

    /// <inheritdoc />
    public bool IsSounding => _viewModel.IsPreviewPlaying;

    /// <inheritdoc />
    public event EventHandler? SoundingChanged;

    /// <inheritdoc />
    public void StopSound()
    {
        // 録音の再生を止める。録音中の録音は止めない
        _viewModel.StopPreview();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_viewModel.IsPreviewPlaying))
        {
            SoundingChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
