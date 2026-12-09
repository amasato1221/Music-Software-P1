using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Core.Layout;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// ListView（GridView 表示）の列幅を一覧の横幅に合わせ、横スクロールを出さないようにする添付プロパティ。
/// ListView に IsEnabled="True"、伸ばしたい列（GridViewColumn）に Weight（正の数）を付ける。
/// </summary>
public static class ListViewColumnFit
{
    /// <summary>列幅の自動調整を使うか（ListView に付ける）。</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(ListViewColumnFit), new PropertyMetadata(false, OnIsEnabledChanged));

    /// <summary>列の重み（GridViewColumn に付ける）。0 以下は幅を変えない。</summary>
    public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached(
        "Weight", typeof(double), typeof(ListViewColumnFit), new PropertyMetadata(0.0));

    /// <summary>枠や余白のぶん、横幅から引く量（ピクセル）。</summary>
    private const double Allowance = 8;

    /// <summary>列幅の自動調整を使うかを取得する。</summary>
    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    /// <summary>列幅の自動調整を使うかを設定する。</summary>
    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>列の重みを取得する。</summary>
    public static double GetWeight(DependencyObject element) => (double)element.GetValue(WeightProperty);

    /// <summary>列の重みを設定する。</summary>
    public static void SetWeight(DependencyObject element, double value) => element.SetValue(WeightProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListView list)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.SizeChanged += OnSizeChanged;
            list.Loaded += OnLoaded;
        }
        else
        {
            list.ClearValue(ScrollViewer.HorizontalScrollBarVisibilityProperty);
            list.SizeChanged -= OnSizeChanged;
            list.Loaded -= OnLoaded;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e) => Refit((ListView)sender);

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e) => Refit((ListView)sender);

    /// <summary>列幅を今の横幅に合わせ直す（列を足したり外したりしたあとに呼ぶ）。</summary>
    public static void Refit(ListView list)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.View is not GridView grid || grid.Columns.Count == 0)
        {
            return;
        }

        double available = list.ActualWidth - list.BorderThickness.Left - list.BorderThickness.Right
                           - SystemParameters.VerticalScrollBarWidth - Allowance;
        var columns = grid.Columns;
        var widths = columns.Select(c => double.IsNaN(c.Width) ? c.ActualWidth : c.Width).ToArray();
        var weights = columns.Select(GetWeight).ToArray();
        var fitted = ColumnWidthFitter.Fit(widths, weights, available);
        for (int i = 0; i < columns.Count; i++)
        {
            if (weights[i] > 0 && columns[i].Width != fitted[i])
            {
                columns[i].Width = fitted[i];
            }
        }
    }
}
