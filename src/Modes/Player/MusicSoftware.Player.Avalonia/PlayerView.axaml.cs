using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Separation;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Player.Avalonia;

/// <summary>
/// プレイヤー画面（Avalonia 版）。表示と操作は ViewModel にバインドし、ここではドラッグ＆ドロップ・絞り込み・窓の表示だけを扱う。
/// </summary>
public partial class PlayerView : UserControl
{
    /// <summary>プレイリストの中で曲を動かすときのデータの形（このアプリの中だけで使う）</summary>
    internal static readonly DataFormat<Track> TrackFormat = DataFormat.CreateInProcessFormat<Track>("MusicSoftware.Player.Track");

    /// <summary>ドラッグを始めるまでに動かす距離（ピクセル。Windows の標準と同じ 4）</summary>
    internal const double DragThreshold = 4;

    private readonly PlayerViewModel _viewModel;
    private Point _dragStart;
    private Track? _dragTrack;
    private PointerPressedEventArgs? _dragPress;
    private YouTubeImportWindow? _youTubeWindow;
    private StemSeparationWindow? _stemWindow;

    /// <summary>XAML の読み込み用（画面の部品だけを作る。アプリでは ViewModel を渡す方を使う）。</summary>
    public PlayerView()
    {
        InitializeComponent();
        _viewModel = null!;
        Tracks = null!;
    }

    /// <summary>作成する。</summary>
    public PlayerView(PlayerViewModel viewModel)
        : this()
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        Tracks = new FilteredTracks(viewModel);

        YouTubeButton.IsVisible = viewModel.YouTubeImport is not null;
        StemSeparationButton.IsVisible = viewModel.StemSeparation is not null;
        if (viewModel.StemSeparation is { } separation)
        {
            // 窓を閉じている間に分離が終わり「開く」を選んだら、窓を開く（分離する曲は変えない）
            separation.ShowWindowRequested += (_, _) => ShowStemWindow(separation);
        }
        TrackList.ItemsSource = Tracks.Items;

        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        TrackList.AddHandler(PointerPressedEvent, OnListPointerPressed, RoutingStrategies.Tunnel);
        TrackList.AddHandler(PointerMovedEvent, OnListPointerMoved, RoutingStrategies.Tunnel);
        TrackList.AddHandler(PointerReleasedEvent, (_, _) => ClearDrag(), RoutingStrategies.Tunnel);
        TrackList.DoubleTapped += OnListDoubleTapped;
        TrackList.KeyDown += (_, e) => e.Handled |= PlaySelectedOnEnter(e.Key, e.KeyModifiers);

        // 右クリック：「送る」（開くたびにその時点の送り先で作り直す、Issue #114）・見つからない曲の「場所を探す…」・一覧から外す（Issue #180）
        SendMenu = new MenuItem { Header = "送る" };
        LocateMenu = new MenuItem { Header = "場所を探す…", Command = viewModel.LocateMissingCommand };
        RemoveMenu = new MenuItem { Header = "一覧から外す", Command = viewModel.RemoveSelectedCommand };
        ShortcutHint.SetGesture(RemoveMenu, "Player.Remove"); // 今のキー割り当てを右に出す（Issue #182）
        RemoveMissingMenu = new MenuItem { Header = "見つからない曲をすべて外す", Command = viewModel.RemoveMissingCommand };
        TrackList.ContextMenu = new ContextMenu { ItemsSource = new Control[] { SendMenu, new Separator(), LocateMenu, RemoveMenu, RemoveMissingMenu } };
        TrackList.ContextMenu.Opening += (_, _) => RefreshSendMenu();
        TrackList.SelectionChanged += (_, _) => SyncSelection();
        DetachedFromVisualTree += (_, _) => Tracks.Dispose();
    }

    /// <summary>絞り込んだプレイリスト（一覧に出すもの）</summary>
    internal FilteredTracks Tracks { get; }

    /// <summary>開いている「URLから取り込み」の窓</summary>
    internal YouTubeImportWindow? YouTubeWindow => _youTubeWindow;

    /// <summary>開いている「パート分離」の窓</summary>
    internal StemSeparationWindow? StemWindow => _stemWindow;

    /// <summary>右クリックの「送る」（下に送り先が並ぶ）</summary>
    internal MenuItem SendMenu { get; } = null!;

    /// <summary>右クリックの「場所を探す…」</summary>
    internal MenuItem LocateMenu { get; } = null!;

    /// <summary>右クリックの「一覧から外す」</summary>
    internal MenuItem RemoveMenu { get; } = null!;

    /// <summary>右クリックの「見つからない曲をすべて外す」</summary>
    internal MenuItem RemoveMissingMenu { get; } = null!;

    /// <summary>右クリックの「送る」の下を、その時点の送り先で作り直し、各項目を使えるか決める。</summary>
    internal void RefreshSendMenu()
    {
        SendMenu.ItemsSource = AudioSendUi.CreateMenuItems(_viewModel.CreateSendMenu());
        SendMenu.IsEnabled = _viewModel.CanSendSelected;
        LocateMenu.IsEnabled = _viewModel.CanLocateSelected;
        RemoveMenu.IsEnabled = _viewModel.CanRemoveSelected;
        RemoveMissingMenu.IsEnabled = _viewModel.HasMissingTracks;
    }

    /// <summary>何曲も選べる一覧の選択を ViewModel へ渡す。</summary>
    internal void SyncSelection() =>
        _viewModel.SetSelectedTracks(TrackList.SelectedItems?.OfType<Track>() ?? Enumerable.Empty<Track>());

    /// <summary>ドラッグ中の曲（テスト用）</summary>
    internal Track? DragTrack => _dragTrack;

    /// <summary>「URLから取り込み」の窓を開く（初回は注意事項への同意を求める）。開いていれば前に出す。</summary>
    internal void OpenYouTubeImport()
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

        _youTubeWindow = new YouTubeImportWindow(import);
        _youTubeWindow.Closed += (_, _) => _youTubeWindow = null;
        ShowWithOwner(_youTubeWindow);
    }

    /// <summary>「パート分離」の窓を開き、選んでいる曲（無ければ再生中の曲）を分離する曲にする。開いていれば前に出す。</summary>
    internal void OpenStemSeparation()
    {
        if (_viewModel.StemSeparation is not { } separation)
        {
            return;
        }

        separation.SetSource(SelectedOrCurrentPath());
        ShowStemWindow(separation);
    }

    /// <summary>「パート分離」の窓を開く。開いていれば前に出す。</summary>
    internal void ShowStemWindow(StemSeparationViewModel separation)
    {
        if (_stemWindow is not null)
        {
            _stemWindow.Activate();
            return;
        }

        _stemWindow = new StemSeparationWindow(separation, SelectedOrCurrentPath);
        _stemWindow.Closed += (_, _) => _stemWindow = null;
        ShowWithOwner(_stemWindow);
    }

    /// <summary>落とされたファイル・フォルダ（パス）をプレイリストに足す。フォルダは中の曲を下の階層まで足す。</summary>
    internal void AddDroppedPaths(IEnumerable<string> paths) =>
        _viewModel.AddFiles(PlayerDrop.ExpandPaths(paths), playNow: false);

    /// <summary>曲をドラッグで落とした行（無ければ最後）へ動かし、動かした曲を選ぶ。</summary>
    internal void MoveDroppedTrack(Track moving, Track? target)
    {
        int from = _viewModel.Tracks.IndexOf(moving);
        int to = PlayerDrop.TargetIndex(_viewModel.Tracks, target);
        _viewModel.MoveTrack(from, to);
        _viewModel.SelectedTrack = moving;
    }

    /// <summary>行をダブルクリックしたら、その曲を再生する（行の外なら何もしない）。</summary>
    internal void PlayTrackAt(object? source)
    {
        if (FindTrack(source) is { } track)
        {
            _viewModel.PlayTrack(track);
        }
    }

    /// <summary>一覧で Enter を押したら、選んでいる曲を再生する（Tab で一覧を選んだときのキー操作、Issue #185）。</summary>
    /// <returns>再生したら true</returns>
    internal bool PlaySelectedOnEnter(Key key, KeyModifiers modifiers)
    {
        if (key != Key.Enter || modifiers != KeyModifiers.None || _viewModel.SelectedTrack is not { } track)
        {
            return false;
        }

        _viewModel.PlayTrack(track);
        return true;
    }

    /// <summary>画面の部品から、その行の曲を探す（行の外なら null）。</summary>
    internal static Track? FindTrack(object? source) => (source as StyledElement)?.DataContext as Track;

    /// <summary>ドラッグ中のデータから、受け付ける操作を決める（ファイルは追加、曲は移動）。</summary>
    /// <remarks>並べ替えの曲はファイルの形も持つ（ほかのモードへ渡すため）ので、曲の形を先に調べる。</remarks>
    internal static DragDropEffects EffectsFor(IDataTransfer data) =>
        data.Contains(TrackFormat) ? DragDropEffects.Move
        : AudioSendUi.HasPaths(data) ? DragDropEffects.Copy
        : DragDropEffects.None;

    private string? SelectedOrCurrentPath() => (_viewModel.SelectedTrack ?? _viewModel.CurrentTrack)?.Path;

    private void ShowWithOwner(Window window)
    {
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }
    }

    private void OnOpenYouTubeImport(object? sender, RoutedEventArgs e) => OpenYouTubeImport();

    private void OnOpenStemSeparation(object? sender, RoutedEventArgs e) => OpenStemSeparation();

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = EffectsFor(e.DataTransfer);
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(TrackFormat) is { } moving)
        {
            MoveDroppedTrack(moving, FindTrack(e.Source));
        }
        else if (AudioSendUi.GetDroppedPaths(e.DataTransfer) is { } paths)
        {
            AddDroppedPaths(paths);
        }

        e.Handled = true;
    }

    private void OnListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragStart = e.GetPosition(TrackList);
        _dragTrack = FindTrack(e.Source);
        _dragPress = e;
    }

    private void OnListPointerMoved(object? sender, PointerEventArgs e)
    {
        Point now = e.GetPosition(TrackList);
        bool leftPressed = e.GetCurrentPoint(TrackList).Properties.IsLeftButtonPressed;
        if (_dragPress is null
            || !PlayerDrop.ShouldStartMove(leftPressed, _dragTrack is not null, _viewModel.SearchText, now.X - _dragStart.X, now.Y - _dragStart.Y, DragThreshold))
        {
            return;
        }

        // 並べ替え用の曲に加えて、ほかのモードの画面へ落とせるようにファイルの場所も入れる
        DataTransfer data = AudioSendUi.CreateDragData(new[] { _dragTrack!.Path });
        data.Add(DataTransferItem.Create(TrackFormat, _dragTrack!));
        PointerPressedEventArgs press = _dragPress;
        ClearDrag();
        _ = DragDrop.DoDragDropAsync(press, data, DragDropEffects.Move | DragDropEffects.Copy);
    }

    private void ClearDrag()
    {
        _dragTrack = null;
        _dragPress = null;
    }

    private void OnListDoubleTapped(object? sender, TappedEventArgs e) => PlayTrackAt(e.Source);
}
