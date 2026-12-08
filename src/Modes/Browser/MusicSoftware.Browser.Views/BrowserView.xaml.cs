using System.Windows.Controls;
using System.Windows.Input;
using MusicSoftware.Browser.ViewModels;

namespace MusicSoftware.Browser.Views;

/// <summary>素材ブラウザの画面（M-06）。</summary>
public partial class BrowserView : UserControl
{
    /// <summary>作成する。</summary>
    public BrowserView()
    {
        InitializeComponent();
    }

    /// <summary>一覧の行をダブルクリックしたら試聴する。</summary>
    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is BrowserViewModel viewModel && viewModel.PreviewCommand.CanExecute(null))
        {
            viewModel.PreviewCommand.Execute(null);
        }
    }
}
