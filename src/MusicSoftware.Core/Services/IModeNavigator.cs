namespace MusicSoftware.Core.Services;

/// <summary>別のモード（タブ）へ切り替える。</summary>
public interface IModeNavigator
{
    /// <summary>表示中のモードID</summary>
    string CurrentModeId { get; }

    /// <summary>指定したモードへ切り替える。存在しないIDの場合は何もしない。</summary>
    void SwitchTo(string modeId);
}
