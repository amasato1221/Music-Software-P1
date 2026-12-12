using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.FileOpen;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Player;

/// <summary>
/// プレイヤーモードの本体。IPlaylistSink も実装しているので、シェルが自動でほかのモードからの曲の追加先につなぐ。
/// IFileOpenTarget は、音声ファイルを起動引数・「プログラムから開く」で渡されたときの受け口。
/// </summary>
public sealed class PlayerModeModule : IModeModule, IPlaylistSink, ISoundSourceMode, IFileOpenTarget
{
    private readonly PlayerViewModel _viewModel;

    /// <summary>作成する。</summary>
    public PlayerModeModule(ModeContext context, PlayerDependencies deps)
    {
        _viewModel = new PlayerViewModel(context, deps);
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    /// <inheritdoc />
    public string Id => ModeIds.Player;

    /// <inheritdoc />
    public string DisplayName => PlayerMode.DisplayName;

    /// <inheritdoc />
    public string Description => PlayerMode.Description;

    /// <inheritdoc />
    public int Order => PlayerMode.Order;

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public object ViewModel => _viewModel;

    /// <summary>表示中か</summary>
    public bool IsActive { get; private set; }

    /// <inheritdoc />
    public void OnActivated() => IsActive = true;

    /// <inheritdoc />
    public void OnDeactivated() => IsActive = false;   // 曲を流すモードなので、別のタブでも再生は続ける（詳細設計書 2.21）

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => _viewModel.HandleKey(key);

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => Task.FromResult(true);   // プレイリストは終了時に自動保存するため確認不要

    /// <inheritdoc />
    public void SaveState() => _viewModel.SaveState();

    /// <inheritdoc />
    public void Enqueue(IEnumerable<string> filePaths, bool playNow) => _viewModel.Enqueue(filePaths, playNow);

    /// <inheritdoc />
    string IFileOpenTarget.ModeId => Id;

    /// <inheritdoc />
    public bool CanOpenFile(string path) => SupportedFormats.IsAudio(path);

    /// <summary>プレイリストに追加し、最初の曲をすぐ再生する。</summary>
    public bool OpenFiles(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _viewModel.Enqueue(paths, playNow: true);
        return paths.Count > 0;
    }

    /// <inheritdoc />
    public void Dispose() => _viewModel.Dispose();

    /// <inheritdoc />
    public bool IsSounding => _viewModel.IsPlaying;

    /// <inheritdoc />
    public event EventHandler? SoundingChanged;

    /// <inheritdoc />
    public void StopSound()
    {
        // 止めた所から続けて聴けるよう、停止ではなく一時停止にする
        if (_viewModel.IsPlaying)
        {
            _viewModel.PlayPause();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_viewModel.IsPlaying))
        {
            SoundingChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
