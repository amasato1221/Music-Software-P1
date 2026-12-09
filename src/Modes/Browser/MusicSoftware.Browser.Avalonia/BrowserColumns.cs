using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using MusicSoftware.Browser.ViewModels;

namespace MusicSoftware.Browser.Avalonia;

/// <summary>
/// 素材の一覧の列（WPF 版の GridView の列と同じ見出し・幅）。
/// 横スクロールを出さないよう、名前・タグ・場所は残りの幅を割合（3:2:1）で分け、ほかは決まった幅にする。
/// 細い表示では <see cref="BrowserPanelLayout.Columns(bool)"/> の列だけにする。
/// </summary>
public static class BrowserColumns
{
    /// <summary>列の決まり</summary>
    /// <param name="Header">見出し（BrowserPanelLayout の列名と同じ）</param>
    /// <param name="Width">幅（決まった幅、または割合）</param>
    /// <param name="Path">行に出す値（AssetItemViewModel のプロパティ名）</param>
    public sealed record Column(string Header, GridLength Width, string Path);

    /// <summary>すべての列（画面の並び順）</summary>
    public static IReadOnlyList<Column> All { get; } = new Column[]
    {
        new("★", new GridLength(28), nameof(AssetItemViewModel.FavoriteMark)),
        new("名前", new GridLength(3, GridUnitType.Star), nameof(AssetItemViewModel.Name)),
        new("種類", new GridLength(100), nameof(AssetItemViewModel.KindText)),
        new("長さ", new GridLength(64), nameof(AssetItemViewModel.DurationText)),
        new("BPM", new GridLength(44), nameof(AssetItemViewModel.BpmText)),
        new("タグ", new GridLength(2, GridUnitType.Star), nameof(AssetItemViewModel.TagsText)),
        new("場所", new GridLength(1, GridUnitType.Star), nameof(AssetItemViewModel.SourceName)),
    };

    /// <summary>表示する列（細い表示なら少なくする）</summary>
    public static IReadOnlyList<Column> Visible(bool compact)
    {
        IReadOnlyList<string> names = BrowserPanelLayout.Columns(compact);
        return All.Where(c => names.Contains(c.Header)).ToList();
    }

    /// <summary>列の幅を並べた Grid を作る。</summary>
    public static Grid CreateGrid(IReadOnlyList<Column> columns)
    {
        var grid = new Grid();
        foreach (Column column in columns)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(column.Width));
        }

        return grid;
    }

    /// <summary>見出しの行を作る。</summary>
    public static Grid CreateHeader(IReadOnlyList<Column> columns, IBrush foreground)
    {
        Grid grid = CreateGrid(columns);
        for (int i = 0; i < columns.Count; i++)
        {
            var text = new TextBlock { Text = columns[i].Header, Foreground = foreground, Margin = new(2, 0) };
            Grid.SetColumn(text, i);
            grid.Children.Add(text);
        }

        return grid;
    }

    /// <summary>一覧の行の見た目を作る（各列の値をバインドする。長い文字は「…」で切る）。</summary>
    public static IDataTemplate CreateRowTemplate(IReadOnlyList<Column> columns) =>
        new FuncDataTemplate<AssetItemViewModel>((_, _) =>
        {
            Grid grid = CreateGrid(columns);
            grid.Background = Brushes.Transparent;
            for (int i = 0; i < columns.Count; i++)
            {
                var text = new TextBlock
                {
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new(2, 0),
                    [!TextBlock.TextProperty] = new Binding(columns[i].Path),
                };
                Grid.SetColumn(text, i);
                grid.Children.Add(text);
            }

            return grid;
        }, supportsRecycling: true);
}
