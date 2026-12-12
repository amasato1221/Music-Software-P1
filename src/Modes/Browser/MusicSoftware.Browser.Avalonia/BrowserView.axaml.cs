using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Browser.Avalonia;

/// <summary>素材ブラウザの画面（M-07、Avalonia 版）。</summary>
public partial class BrowserView : UserControl
{
    private bool? _compact;

    /// <summary>作成する（DataContext に BrowserViewModel を入れて使う）。</summary>
    public BrowserView()
    {
        InitializeComponent();
        ItemList.DoubleTapped += (_, _) => PreviewSelected();

        // 音声の項目は、ほかのモードの画面（シーケンサー・サンプラー・オーディオ編集）へドラッグで渡せる
        AudioSendUi.AttachDragSource(ItemList, item => (item as AssetItemViewModel)?.DragFilePath);
        Root.SizeChanged += (_, e) => ApplyWidth(e.NewSize.Width);
        ApplyWidth(double.NaN);
    }

    /// <summary>細い表示か（パネルの幅で変わる）</summary>
    public bool IsCompact => _compact == true;

    /// <summary>今出している列の見出し（テスト用）</summary>
    internal IReadOnlyList<string> VisibleColumns { get; private set; } = Array.Empty<string>();

    /// <summary>選んだ素材を試聴する（試聴できないときは何もしない）。一覧の行をダブルクリックしたとき。</summary>
    internal void PreviewSelected()
    {
        if (DataContext is BrowserViewModel viewModel && viewModel.PreviewCommand.CanExecute(null))
        {
            viewModel.PreviewCommand.Execute(null);
        }
    }

    /// <summary>幅に合わせて、一覧の列と入力欄の幅を切り替える（切り替わるときだけ作り直す）。</summary>
    internal void ApplyWidth(double width)
    {
        bool compact = BrowserPanelLayout.IsCompact(width);
        if (_compact == compact)
        {
            return;
        }

        _compact = compact;
        IReadOnlyList<BrowserColumns.Column> columns = BrowserColumns.Visible(compact);
        VisibleColumns = columns.Select(c => c.Header).ToList();
        HeaderHost.Content = BrowserColumns.CreateHeader(columns, ThemeBrushes.TextDim);
        ItemList.ItemTemplate = BrowserColumns.CreateRowTemplate(columns);
        SearchBox.Width = BrowserPanelLayout.SearchBoxWidth(compact);
        TagBox.Width = BrowserPanelLayout.TagBoxWidth(compact);
    }
}
