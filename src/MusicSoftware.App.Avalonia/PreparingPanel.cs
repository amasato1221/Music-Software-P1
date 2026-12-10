using Avalonia.Controls;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.App.Avalonia;

/// <summary>
/// 画面がまだないパネルのモード（素材ブラウザ）の「準備中」。モード画面ではなくパネルとして置く（WPF 版と同じ場所）。
/// </summary>
internal sealed class PreparingPanelModule : IModeModule, IDockPanelMode
{
    private readonly PlaceholderModeModule _inner;

    /// <summary>作成する。</summary>
    public PreparingPanelModule(PlaceholderModeModule inner, DockPanelSide side, double size)
    {
        _inner = inner;
        DefaultSide = side;
        DefaultSize = size;
    }

    /// <inheritdoc />
    public string Id => _inner.Id;

    /// <inheritdoc />
    public string DisplayName => _inner.DisplayName;

    /// <inheritdoc />
    public string Description => _inner.Description;

    /// <inheritdoc />
    public int Order => _inner.Order;

    /// <inheritdoc />
    public bool IsAvailable => _inner.IsAvailable;

    /// <inheritdoc />
    public object ViewModel => _inner.ViewModel;

    /// <inheritdoc />
    public DockPanelSide DefaultSide { get; }

    /// <inheritdoc />
    public double DefaultSize { get; }

    /// <inheritdoc />
    public void OnActivated() => _inner.OnActivated();

    /// <inheritdoc />
    public void OnDeactivated() => _inner.OnDeactivated();

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => _inner.HandleKey(key);

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => _inner.CanCloseAsync();

    /// <inheritdoc />
    public void SaveState() => _inner.SaveState();

    /// <inheritdoc />
    public void Dispose() => _inner.Dispose();
}

/// <summary>パネルの「準備中」を作る。</summary>
internal sealed class PreparingPanelViewFactory : IModeViewFactory
{
    private readonly PlaceholderModeModule _inner;

    /// <summary>作成する。</summary>
    public PreparingPanelViewFactory(PlaceholderModeModule inner, DockPanelSide side, double size)
    {
        _inner = inner;
        Module = new PreparingPanelModule(inner, side, size);
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control CreateView() => new PlaceholderView((PlaceholderViewModel)_inner.ViewModel);
}
