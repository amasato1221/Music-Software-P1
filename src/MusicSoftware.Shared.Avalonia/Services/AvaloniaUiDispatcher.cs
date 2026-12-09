using Avalonia.Threading;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Shared.Avalonia.Services;

/// <summary>Avalonia の Dispatcher を使った IUiDispatcher の実装（WPF 版の WpfUiDispatcher と同じ役割）。</summary>
public sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    private readonly Dispatcher _dispatcher;
    private volatile bool _shutdownStarted;

    /// <summary>作成する。</summary>
    public AvaloniaUiDispatcher(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

        // 終了処理が始まったら、もう画面の処理を頼まない（WPF 版の HasShutdownStarted と同じ）
        _dispatcher.ShutdownStarted += (_, _) => OnShutdownStarted();
    }

    /// <summary>画面のスレッドの Dispatcher で作る。</summary>
    public static AvaloniaUiDispatcher UIThread { get; } = new(Dispatcher.UIThread);

    /// <inheritdoc />
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_shutdownStarted)
        {
            return;
        }

        _dispatcher.Post(action);
    }

    /// <inheritdoc />
    public bool CheckAccess() => _dispatcher.CheckAccess();

    /// <summary>終了処理が始まった（Dispatcher の知らせ。テストからも呼ぶ）。</summary>
    internal void OnShutdownStarted() => _shutdownStarted = true;
}
