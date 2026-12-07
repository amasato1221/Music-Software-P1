using System.Windows.Threading;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Shared.Wpf.Services;

/// <summary>WPF の Dispatcher を使った IUiDispatcher の実装。</summary>
public sealed class WpfUiDispatcher : IUiDispatcher
{
    private readonly Dispatcher _dispatcher;

    /// <summary>作成する（UIスレッドで呼ぶ）。</summary>
    public WpfUiDispatcher(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    /// <inheritdoc />
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_dispatcher.HasShutdownStarted)
        {
            return;
        }

        _dispatcher.BeginInvoke(action);
    }

    /// <inheritdoc />
    public bool CheckAccess() => _dispatcher.CheckAccess();
}
