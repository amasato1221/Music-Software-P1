using MusicSoftware.Audio.Modes;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Browser;

/// <summary>素材ブラウザのモード本体。</summary>
public sealed class BrowserModeModule : IModeModule
{
    private readonly ModeContext _context;
    private readonly BrowserServices _services;
    private bool _disposed;

    /// <summary>作成する。</summary>
    public BrowserModeModule(ModeContext context, BrowserServices services)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        BrowserViewModel = new BrowserViewModel(services, context.Settings.Load<BrowserSettings>(BrowserMode.Id));
    }

    /// <inheritdoc />
    public string Id => BrowserMode.Id;

    /// <inheritdoc />
    public string DisplayName => BrowserMode.DisplayName;

    /// <inheritdoc />
    public string Description => BrowserMode.Description;

    /// <inheritdoc />
    public int Order => BrowserMode.Order;

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public object ViewModel => BrowserViewModel;

    /// <summary>画面の ViewModel</summary>
    public BrowserViewModel BrowserViewModel { get; }

    /// <inheritdoc />
    public void OnActivated() => _ = BrowserViewModel.ActivateAsync();

    /// <inheritdoc />
    public void OnDeactivated() => BrowserViewModel.Deactivate();

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => false;

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => Task.FromResult(true);

    /// <inheritdoc />
    public void SaveState() => _context.Settings.Save(BrowserMode.Id, BrowserViewModel.CreateSettings());

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _services.Previewer.Dispose();
    }
}
