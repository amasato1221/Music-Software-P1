using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace MusicSoftware.App.Avalonia.Docking;

/// <summary>
/// モード画面・パネルの中身を表示する入れ物。中身（<see cref="IModeDockable.View"/>）が変わったら差し替える
/// （全画面表示の間は中身を外すため）。
/// </summary>
internal sealed class DockableViewHost : ContentControl
{
    private readonly IModeDockable _dockable;

    /// <summary>作成する。</summary>
    public DockableViewHost(IModeDockable dockable)
    {
        _dockable = dockable;
        ShowView();
        if (dockable is INotifyPropertyChanged notify)
        {
            notify.PropertyChanged += OnDockablePropertyChanged;
        }
    }

    /// <summary>
    /// ドッキング部品に登録する、モードの中身を表示するテンプレート。
    /// 型だけの指定だと中身が null の表示枠（モード画面の中の ContentPresenter など）にも当たるため、null は対象外にする。
    /// </summary>
    public static IDataTemplate ViewTemplate { get; } = new FuncDataTemplate<IModeDockable>(dockable => dockable is not null, (dockable, _) => new DockableViewHost(dockable), supportsRecycling: false);

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(global::Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ShowView();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(global::Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        // 画面から外れたら中身を手放す（隠したパネルを戻したときなど、ドッキング部品が新しい入れ物を作るため）
        if (ReferenceEquals(Content, _dockable.View))
        {
            Content = null;
        }
    }

    private void OnDockablePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IModeDockable.View))
        {
            ShowView();
        }
    }

    // 中身を表示する。ほかの入れ物がまだ持っていれば、そこから外してから持つ（1つの画面は2か所に置けないため）
    private void ShowView()
    {
        Control? view = _dockable.View;
        if (view?.Parent is DockableViewHost other && !ReferenceEquals(other, this))
        {
            other.Content = null;
        }

        Content = view;
    }
}
