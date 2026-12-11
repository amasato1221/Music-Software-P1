using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Player;

/// <summary>
/// プレイヤーモードの本体。IPlaylistSink も実装しているので、シェルが自動でほかのモードからの曲の追加先につなぐ。
/// </summary>
public sealed class PlayerModeModule : IModeModule, IPlaylistSink, IFileCommandMode
{
    private readonly PlayerViewModel _viewModel;

    /// <summary>作成する。</summary>
    public PlayerModeModule(ModeContext context, PlayerDependencies deps)
    {
        _viewModel = new PlayerViewModel(context, deps);
        _viewModel.FileUsed += (_, path) => FileUsed?.Invoke(this, path);
    }

    /// <inheritdoc />
    public event EventHandler<string>? FileUsed;

    /// <inheritdoc />
    public string? FileCommandName(FileCommand command) => command switch
    {
        FileCommand.Open => "曲を追加",
        FileCommand.Save => "プレイリスト",
        _ => null,   // 新規・名前を付けて保存・書き出しはない（保存はいつも保存先を選ぶ）
    };

    /// <inheritdoc />
    public bool CanExecuteFileCommand(FileCommand command) => true;

    /// <inheritdoc />
    public void ExecuteFileCommand(FileCommand command)
    {
        if (command == FileCommand.Open)
        {
            _viewModel.AddFilesFromDialog();
        }
        else
        {
            _viewModel.SavePlaylistFromDialog();
        }
    }

    /// <inheritdoc />
    public bool OpenRecentFile(string path) => _viewModel.OpenRecentFile(path);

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
    public void OnDeactivated() => IsActive = false;   // 別のタブでも再生は続ける

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => _viewModel.HandleKey(key);

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => Task.FromResult(true);   // プレイリストは終了時に自動保存するため確認不要

    /// <inheritdoc />
    public void SaveState() => _viewModel.SaveState();

    /// <inheritdoc />
    public void Enqueue(IEnumerable<string> filePaths, bool playNow) => _viewModel.Enqueue(filePaths, playNow);

    /// <inheritdoc />
    public void Dispose() => _viewModel.Dispose();
}
