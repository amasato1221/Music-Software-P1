using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Tests.Fakes;

/// <summary>ファイル操作に対応したモード（対応する操作・押せるか・開けるかを自由に決められる）。</summary>
public sealed class FakeFileMode(string id, int order) : IModeModule, IFileCommandMode
{
    private readonly FakeMode _inner = new(id, order);

    public event EventHandler<string>? FileUsed;

    /// <summary>対応する操作と、そのメニューに添える名前</summary>
    public Dictionary<FileCommand, string> Names { get; } = new();

    /// <summary>今押せるか（初期値は押せる）</summary>
    public bool CanExecute { get; set; } = true;

    /// <summary>最近使ったファイルを開けるか</summary>
    public bool OpenResult { get; set; } = true;

    public List<string> Calls => _inner.Calls;

    public string Id => _inner.Id;
    public string DisplayName => _inner.DisplayName;
    public string Description => _inner.Description;
    public int Order => _inner.Order;
    public bool IsAvailable => true;
    public object ViewModel => _inner.ViewModel;
    public Func<KeyInput, bool> KeyHandler { get => _inner.KeyHandler; set => _inner.KeyHandler = value; }

    public string? FileCommandName(FileCommand command) => Names.TryGetValue(command, out string? name) ? name : null;
    public bool CanExecuteFileCommand(FileCommand command) => CanExecute;
    public void ExecuteFileCommand(FileCommand command) => Calls.Add("File:" + command);

    public bool OpenRecentFile(string path)
    {
        Calls.Add("Recent:" + path);
        return OpenResult;
    }

    /// <summary>モードがファイルを開いた・保存したことにする。</summary>
    public void RaiseFileUsed(string path) => FileUsed?.Invoke(this, path);

    public void OnActivated() => _inner.OnActivated();
    public void OnDeactivated() => _inner.OnDeactivated();
    public bool HandleKey(KeyInput key) => _inner.HandleKey(key);
    public Task<bool> CanCloseAsync() => _inner.CanCloseAsync();
    public void SaveState() => _inner.SaveState();
    public void Dispose() => _inner.Dispose();
}
