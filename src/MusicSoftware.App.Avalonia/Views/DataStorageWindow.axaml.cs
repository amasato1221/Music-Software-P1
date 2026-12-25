using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>「データと容量」画面（設定 → データと容量…、Issue #183）。開いたら容量を数える。</summary>
public partial class DataStorageWindow : DialogWindow
{
    /// <summary>デザイナー用。</summary>
    public DataStorageWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    public DataStorageWindow(DataStorageViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        Opened += (_, _) => _ = viewModel.RefreshAsync();
    }
}
