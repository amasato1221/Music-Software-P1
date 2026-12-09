using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Tests.Fakes;

/// <summary>パネルとして置くモード（素材ブラウザの代わり）。</summary>
public sealed class FakePanelMode(string id, int order, DockPanelSide side = DockPanelSide.Left, double size = 300) : IModeModule, IDockPanelMode
{
    private readonly FakeMode _inner = new(id, order);

    public List<string> Calls => _inner.Calls;
    public Func<KeyInput, bool> KeyHandler { get => _inner.KeyHandler; set => _inner.KeyHandler = value; }
    public DockPanelSide DefaultSide { get; } = side;
    public double DefaultSize { get; } = size;
    public string Id => _inner.Id;
    public string DisplayName => _inner.DisplayName;
    public string Description => _inner.Description;
    public int Order => _inner.Order;
    public bool IsAvailable => true;
    public object ViewModel => _inner.ViewModel;
    public void OnActivated() => _inner.OnActivated();
    public void OnDeactivated() => _inner.OnDeactivated();
    public bool HandleKey(KeyInput key) => _inner.HandleKey(key);
    public Task<bool> CanCloseAsync() => _inner.CanCloseAsync();
    public void SaveState() => _inner.SaveState();
    public void Dispose() => _inner.Dispose();
}
