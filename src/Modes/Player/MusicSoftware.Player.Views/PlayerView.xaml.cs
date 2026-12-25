using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Separation;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Player.Views;

/// <summary>
/// プレイヤー画面。表示と操作は ViewModel にバインドし、ここではドラッグ＆ドロップと絞り込みだけを扱う。
/// プレイリストの曲は、右クリックの「送る」やドラッグでほかのモードへも渡せる（Issue #114）。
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

        // 右クリック：「送る」（開くたびにその時点の送り先で作り直す）・見つからない曲の「場所を探す…」・一覧から外す
        var sendMenu = new MenuItem { Header = "送る" };
        var locateMenu = new MenuItem { Header = "場所を探す…", Command = viewModel.LocateMissingCommand };
        var removeMenu = new MenuItem { Header = "一覧から外す", Command = viewModel.RemoveSelectedCommand };
        ShortcutHint.SetGesture(removeMenu, "Player.Remove"); // 今のキー割り当てを右に出す（Issue #182）
        var removeMissingMenu = new MenuItem { Header = "見つからない曲をすべて外す", Command = viewModel.RemoveMissingCommand };
        TrackList.ContextMenu = new ContextMenu { Items = { sendMenu, new Separator(), locateMenu, removeMenu, removeMissingMenu } };
        TrackList.ContextMenuOpening += (_, _) =>
        {
            sendMenu.Items.Clear();
            foreach (MenuItem item in AudioSendUi.CreateMenuItems(_viewModel.CreateSendMenu()))
            {
                sendMenu.Items.Add(item);
            }

            sendMenu.IsEnabled = _viewModel.CanSendSelected;
            locateMenu.IsEnabled = _viewModel.CanLocateSelected;
            removeMenu.IsEnabled = _viewModel.CanRemoveSelected;
            removeMissingMenu.IsEnabled = _viewModel.HasMissingTracks;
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
        // 並べ替えの曲はファイルの形も持つ（ほかのモードへ渡すため）ので、曲の形を先に調べる
        e.Effects = e.Data.GetDataPresent(TrackDragFormat) ? DragDropEffects.Move
            : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(TrackDragFormat) is Track moving)
        {
            Track? target = FindTrack(e.OriginalSource as DependencyObject);
            int from = _viewModel.Tracks.IndexOf(moving);
            int to = target is null ? _viewModel.Tracks.Count - 1 : _viewModel.Tracks.IndexOf(target);
            _viewModel.MoveTrack(from, to);
            _viewModel.SelectedTrack = moving;
        }
        else if (e.Data.GetData(DataFormats.FileDrop) is string[] dropped)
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
        // 並べ替え用の曲に加えて、ほかのモードの画面へ落とせるようにファイルの形も入れる
        DataObject data = AudioSendUi.CreateDragData(new[] { track.Path });
        data.SetData(TrackDragFormat, track);
        DragDrop.DoDragDrop(TrackList, data, DragDropEffects.Move | DragDropEffects.Copy);
    }

    /// <summary>一覧で Enter を押したら、選んでいる曲を再生する（Tab で一覧を選んだときのキー操作、Issue #185）。</summary>
    private void OnTrackListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && _viewModel.SelectedTrack is { } track)
        {
            _viewModel.PlayTrack(track);
            e.Handled = true;
        }
    }

    /// <summary>何曲も選べる一覧の選択を ViewModel へ渡す。</summary>
    private void OnTrackSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        _viewModel.SetSelectedTracks(TrackList.SelectedItems.OfType<Track>());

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
