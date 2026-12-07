using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Player;

/// <summary>
/// プレイヤーモードの入口。画面側の PlayerModeViewFactory が、再生エンジンなどの部品をそろえてここから作る。
/// </summary>
public static class PlayerMode
{
    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "プレイヤー";

    /// <summary>説明</summary>
    public const string Description = "音楽ファイルの再生・プレイリスト・イコライザー";

    /// <summary>タブの並び順</summary>
    public const int Order = 10;

    /// <summary>モードを作る。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="deps">再生エンジンなどの部品</param>
    public static IModeModule Create(ModeContext context, PlayerDependencies deps)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(deps);
        return new PlayerModeModule(context, deps);
    }
}
