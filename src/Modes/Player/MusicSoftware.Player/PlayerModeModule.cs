using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.FileOpen;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Player;

/// <summary>
/// プレイヤーモードの本体。IPlaylistSink も実装しているので、シェルが自動でほかのモードからの曲の追加先につなぐ。
/// IFileOpenTarget は、音声ファイルを起動引数・「プログラムから開く」で渡されたときの受け口。
/// </summary>
public sealed class PlayerModeModule : IModeModule, IUndoableMode, IPlaylistSink, ISoundSourceMode, IFileOpenTarget, IFileCommandMode
{
    private readonly PlayerViewModel _viewModel;

    /// <summary>作成する。</summary>
    public PlayerModeModule(ModeContext context, PlayerDependencies deps)
    {
        _viewModel = new PlayerViewModel(context, deps);
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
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

    /// <inheritdoc />
    public UndoHistory History => _viewModel.History;   // プレイリストの操作（Issue #171）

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
    public bool CanOpenFile(string path) => SupportedFormats.IsAudio(path) || SupportedFormats.IsPlaylist(path);

    /// <summary>
    /// 曲だけならプレイリストに追加し、最初の曲をすぐ再生する。
    /// プレイリスト（.m3u8・.m3u。DJ1 から渡されたものなど）があれば、最初のプレイリストで今の一覧を置き換え（再生はしない。Ctrl+Z で戻せる）、
    /// ほかのファイルはその後ろに足す。
    /// </summary>
    public bool OpenFiles(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        int index = paths.ToList().FindIndex(SupportedFormats.IsPlaylist);
        if (index < 0)
        {
            _viewModel.Enqueue(paths, playNow: true);
            return paths.Count > 0;
        }

        bool opened = _viewModel.OpenRecentFile(paths[index]);
        string[] rest = paths.Where((_, i) => i != index).ToArray();
        if (rest.Length > 0 && _viewModel.AddFiles(rest, playNow: false) > 0)
        {
            opened = true;
        }

        return opened;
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
