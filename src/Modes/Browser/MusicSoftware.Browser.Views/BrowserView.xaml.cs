using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Browser.Views;

/// <summary>素材ブラウザの画面（M-07）。</summary>
public partial class BrowserView : UserControl
{
    // XAML に書いたすべての列（細い表示で外した列を戻すために覚えておく）
    private readonly List<GridViewColumn> _allColumns;
    private bool? _compact;

    /// <summary>作成する。</summary>
    public BrowserView()
    {
        InitializeComponent();
        _allColumns = ItemColumns.Columns.ToList();

        // 音声の項目は、ほかのモードの画面（シーケンサー・サンプラー・オーディオ編集）へドラッグで渡せる
        AudioSendUi.AttachDragSource(ItemList, item => (item as AssetItemViewModel)?.DragFilePath);
    }

    /// <summary>細い表示か（パネルの幅で変わる）</summary>
    public bool IsCompact => _compact == true;

    /// <summary>一覧の行をダブルクリックしたら試聴する。</summary>
    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is BrowserViewModel viewModel && viewModel.PreviewCommand.CanExecute(null))
        {
            viewModel.PreviewCommand.Execute(null);
        }
    }

    private void OnRootSizeChanged(object sender, SizeChangedEventArgs e) => ApplyWidth(e.NewSize.Width);

    /// <summary>幅に合わせて、一覧の列と入力欄の幅を切り替える（切り替わるときだけ作り直す）。</summary>
    private void ApplyWidth(double width)
    {
        bool compact = BrowserPanelLayout.IsCompact(width);
        if (_compact == compact)
        {
            return;
        }

        _compact = compact;
        IReadOnlyList<string> visible = BrowserPanelLayout.Columns(compact);
        ItemColumns.Columns.Clear();
        foreach (GridViewColumn column in _allColumns.Where(c => visible.Contains(c.Header as string ?? string.Empty)))
        {
            ItemColumns.Columns.Add(column);
        }

        SearchBox.Width = BrowserPanelLayout.SearchBoxWidth(compact);
        TagBox.Width = BrowserPanelLayout.TagBoxWidth(compact);
        ListViewColumnFit.Refit(ItemList);
    }
}
