using MusicSoftware.Audio.Modes;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Browser;

/// <summary>
/// 素材ブラウザのモード本体。ほかのモード画面と同時に見られるよう、左に置く小さなパネルとして表示する（詳細設計書 2.13）。
/// </summary>
public sealed class BrowserModeModule : IModeModule, IDockPanelMode, ISoundSourceMode
{
    /// <summary>パネルの最初の幅（ピクセル）</summary>
    public const double PanelWidth = 320;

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
    public DockPanelSide DefaultSide => DockPanelSide.Left;

    /// <inheritdoc />
    public double DefaultSize => PanelWidth;

    /// <inheritdoc />
    public object ViewModel => BrowserViewModel;

    /// <summary>画面の ViewModel</summary>
    public BrowserViewModel BrowserViewModel { get; }

    /// <inheritdoc />
    public void OnActivated() => _ = BrowserViewModel.ActivateAsync();

    /// <inheritdoc />
    public void OnDeactivated() => BrowserViewModel.Deactivate();   // 試聴なので、パネルを隠したら止める（詳細設計書 2.20）

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => false;

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => Task.FromResult(true);

    /// <inheritdoc />
    public void SaveState() => _context.Settings.Save(BrowserMode.Id, BrowserViewModel.CreateSettings());

    /// <summary>試聴は短い音なので、ステータスバーの「再生中」には出さない（詳細設計書 2.20）。</summary>
    public bool IsSounding => false;

    /// <inheritdoc />
    public event EventHandler? SoundingChanged
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public void StopSound() => BrowserViewModel.Deactivate();   // 試聴を止める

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
