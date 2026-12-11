using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Views;

/// <summary>
/// プレイヤー画面。表示と操作は ViewModel にバインドし、ここではドラッグ＆ドロップと絞り込みだけを扱う。
/// </summary>
public partial class PlayerView : UserControl
{
    private const string TrackDragFormat = "MusicSoftware.Player.Track";

    private readonly PlayerViewModel _viewModel;
    private Point _dragStart;
    private Track? _dragTrack;
    private YouTubeImportWindow? _youTubeWindow;
    private StemSeparationWindow? _stemWindow;

    /// <summary>作成する。</summary>
    public PlayerView(PlayerViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        YouTubeButton.Visibility = viewModel.YouTubeImport is null ? Visibility.Collapsed : Visibility.Visible;
        StemSeparationButton.Visibility = viewModel.StemSeparation is null ? Visibility.Collapsed : Visibility.Visible;
        if (viewModel.StemSeparation is { } separation)
        {
            // 窓を閉じている間に分離が終わり「開く」を選んだら、窓を開く（分離する曲は変えない）
            separation.ShowWindowRequested += (_, _) => ShowStemWindow(separation);
        }

        // 検索文字で一覧を絞り込む
        ICollectionView view = CollectionViewSource.GetDefaultView(viewModel.Tracks);
        view.Filter = item => item is Track track && viewModel.Matches(track);
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlayerViewModel.SearchText))
            {
                view.Refresh();
            }
        };
    }

    /// <summary>「URLから取り込み」の窓を開く（初回は注意事項への同意を求める）。開いていれば前に出す。</summary>
    private void OnOpenYouTubeImport(object sender, RoutedEventArgs e)
    {
        if (_viewModel.YouTubeImport is not { } import)
        {
            return;
        }

        if (_youTubeWindow is not null)
        {
            _youTubeWindow.Activate();
            return;
        }

        if (!import.EnsureConsent())
        {
            return;
        }

        _youTubeWindow = new YouTubeImportWindow(import) { Owner = Window.GetWindow(this) };
        _youTubeWindow.Closed += (_, _) => _youTubeWindow = null;
        _youTubeWindow.Show();
    }

    /// <summary>「パート分離」の窓を開き、選んでいる曲（無ければ再生中の曲）を分離する曲にする。開いていれば前に出す。</summary>
    private void OnOpenStemSeparation(object sender, RoutedEventArgs e)
    {
        if (_viewModel.StemSeparation is not { } separation)
        {
            return;
        }

        separation.SetSource(SelectedOrCurrentPath());
        ShowStemWindow(separation);
    }

    /// <summary>「パート分離」の窓を開く。開いていれば前に出す。</summary>
    private void ShowStemWindow(StemSeparationViewModel separation)
    {
        if (_stemWindow is not null)
        {
            _stemWindow.Activate();
            return;
        }

        _stemWindow = new StemSeparationWindow(separation, SelectedOrCurrentPath) { Owner = Window.GetWindow(this) };
        _stemWindow.Closed += (_, _) => _stemWindow = null;
        _stemWindow.Show();
    }

    private string? SelectedOrCurrentPath() => (_viewModel.SelectedTrack ?? _viewModel.CurrentTrack)?.Path;

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy
            : e.Data.GetDataPresent(TrackDragFormat) ? DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] dropped)
        {
            // フォルダは中の曲を下の階層まで追加する
            var files = new List<string>();
            foreach (string path in dropped)
            {
                if (System.IO.Directory.Exists(path))
                {
                    files.AddRange(System.IO.Directory.EnumerateFiles(path, "*", System.IO.SearchOption.AllDirectories)
                        .Where(SupportedFormats.IsAudio).Order(StringComparer.OrdinalIgnoreCase));
                }
                else
                {
                    files.Add(path);
                }
            }

            _viewModel.AddFiles(files, playNow: false);
        }
        else if (e.Data.GetData(TrackDragFormat) is Track moving)
        {
            Track? target = FindTrack(e.OriginalSource as DependencyObject);
            int from = _viewModel.Tracks.IndexOf(moving);
            int to = target is null ? _viewModel.Tracks.Count - 1 : _viewModel.Tracks.IndexOf(target);
            _viewModel.MoveTrack(from, to);
            _viewModel.SelectedTrack = moving;
        }

        e.Handled = true;
    }

    private void OnListMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(TrackList);
        _dragTrack = FindTrack(e.OriginalSource as DependencyObject);
    }

    private void OnListMouseMove(object sender, MouseEventArgs e)
    {
        // 絞り込み中は並びが見た目と違うため並べ替えない
        if (e.LeftButton != MouseButtonState.Pressed || _dragTrack is null || _viewModel.SearchText.Length > 0)
        {
            return;
        }

        Vector moved = e.GetPosition(TrackList) - _dragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        Track track = _dragTrack;
        _dragTrack = null;
        DragDrop.DoDragDrop(TrackList, new DataObject(TrackDragFormat, track), DragDropEffects.Move);
    }

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        Track? track = FindTrack(e.OriginalSource as DependencyObject);
        if (track is not null)
        {
            _viewModel.PlayTrack(track);
        }
    }

    /// <summary>マウスの下にある行の曲を探す。</summary>
    private static Track? FindTrack(DependencyObject? element)
    {
        while (element is not null and not ListViewItem)
        {
            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }

        return (element as ListViewItem)?.DataContext as Track;
    }
}
