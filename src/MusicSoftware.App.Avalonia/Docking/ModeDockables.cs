using Avalonia.Controls;
using Dock.Model.Mvvm.Controls;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.App.Avalonia.Docking;

/// <summary>ドッキングに置く中身（モード1つ分の画面）。</summary>
/// <param name="Module">モード</param>
/// <param name="View">モードの画面</param>
internal sealed record DockItem(IModeModule Module, Control View);

/// <summary>中身（モード画面・パネル）に共通のこと。</summary>
internal interface IModeDockable
{
    /// <summary>モード</summary>
    IModeModule Module { get; }

    /// <summary>
    /// 表示する画面。全画面表示の間だけ null にして、画面を全画面用の置き場所へ移す
    /// （1つの画面は2か所に置けないため）。
    /// </summary>
    Control? View { get; set; }
}

/// <summary>中央に置くモード画面（タブ）。閉じられない（消えると戻せないため）。</summary>
internal sealed class ModeDocument : Document, IModeDockable
{
    private Control? _view;

    /// <summary>作成する。</summary>
    public ModeDocument(DockItem item)
    {
        Module = item.Module;
        _view = item.View;
        Id = item.Module.Id;
        Title = item.Module.DisplayName;
        CanClose = false;
        CanFloat = true;
        CanPin = false;
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control? View
    {
        get => _view;
        set => SetProperty(ref _view, value);
    }
}

/// <summary>
/// 周りに置くパネル（素材ブラウザなど）。× は「隠す」になり、表示メニューで戻せる。自動で隠す（ピン留めの解除）もできる。
/// </summary>
internal sealed class ModePanel : Tool, IModeDockable
{
    private Control? _view;

    /// <summary>作成する。</summary>
    public ModePanel(DockItem item)
    {
        Module = item.Module;
        _view = item.View;
        Id = item.Module.Id;
        Title = item.Module.DisplayName;
        CanClose = true;
        CanFloat = true;
        CanPin = true;
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control? View
    {
        get => _view;
        set => SetProperty(ref _view, value);
    }
}
