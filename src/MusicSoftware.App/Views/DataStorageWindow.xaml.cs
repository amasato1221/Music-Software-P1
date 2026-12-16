using System.Windows;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>「データと容量」画面（設定 → データと容量…、Issue #183）。開いたら容量を数える。</summary>
public partial class DataStorageWindow : Window
{
    /// <summary>作成する。</summary>
    public DataStorageWindow(DataStorageViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Loaded += (_, _) => _ = viewModel.RefreshAsync();
    }
}
