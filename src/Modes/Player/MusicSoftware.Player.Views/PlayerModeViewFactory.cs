using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Wpf.Modes;

namespace MusicSoftware.Player.Views;

/// <summary>
/// プレイヤーモードのロジックと画面を作る。App の ModeCatalog に登録済み。
/// プレイヤー担当は、画面ができたら CreateView が本物の画面を返すように変更する。
/// </summary>
public sealed class PlayerModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public PlayerModeViewFactory(ModeContext context)
    {
        Module = PlayerMode.Create(context);
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        PlaceholderViewModel placeholder => new PlaceholderView(placeholder),
        _ => throw new InvalidOperationException("プレイヤーの画面がまだありません。"),
    };
}
