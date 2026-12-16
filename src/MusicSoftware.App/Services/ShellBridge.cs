using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Services;

/// <summary>
/// モードを作る時点ではシェル（ShellViewModel）がまだないため、
/// ステータス表示とモード切替をいったんここで受け、シェルができたら転送する。
/// </summary>
public sealed class ShellBridge : IStatusReporter, IModeNavigator
{
    private StatusNotice? _pendingStatus;
    private ShellViewModel? _shell;

    /// <summary>転送先のシェル</summary>
    public ShellViewModel? Shell
    {
        get => _shell;
        set
        {
            _shell = value;
            if (_shell is not null && _pendingStatus is not null)
            {
                _shell.Report(_pendingStatus);
                _pendingStatus = null;
            }
        }
    }

    /// <inheritdoc />
    public string CurrentModeId => Shell?.CurrentModeId ?? string.Empty;

    /// <inheritdoc />
    public void Report(string message) => Report(new StatusNotice(message ?? string.Empty));

    /// <inheritdoc />
    public void Report(StatusNotice message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (Shell is null)
        {
            _pendingStatus = message;
            return;
        }

        Shell.Report(message);
    }

    /// <inheritdoc />
    public void SwitchTo(string modeId) => Shell?.SwitchTo(modeId);
}
