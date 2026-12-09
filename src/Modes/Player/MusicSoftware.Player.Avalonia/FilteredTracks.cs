using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using MusicSoftware.Player.Models;

namespace MusicSoftware.Player.Avalonia;

/// <summary>
/// 検索文字で絞り込んだプレイリスト（WPF 版の CollectionView のフィルターの代わり）。
/// プレイリストが変わったとき・検索文字が変わったときに作り直す。
/// </summary>
public sealed class FilteredTracks : IDisposable
{
    private readonly PlayerViewModel _viewModel;

    /// <summary>作成して、今のプレイリストで中身を作る。</summary>
    public FilteredTracks(PlayerViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _viewModel.Tracks.CollectionChanged += OnTracksChanged;
        _viewModel.PropertyChanged += OnViewModelChanged;
        Refresh();
    }

    /// <summary>表示する曲（プレイリストの順）</summary>
    public ObservableCollection<Track> Items { get; } = new();

    /// <summary>作り直した回数（テスト用）</summary>
    internal int RefreshCount { get; private set; }

    /// <summary>
    /// 作り直す。中身が同じならそのままにする（選んでいる行が外れないように）。
    /// </summary>
    public void Refresh()
    {
        List<Track> wanted = _viewModel.Tracks.Where(_viewModel.Matches).ToList();
        if (wanted.SequenceEqual(Items))
        {
            return;
        }

        // 一覧を作り直すと画面の選択が外れるので、選んでいた曲が残るなら選び直す
        Track? selected = _viewModel.SelectedTrack;
        RefreshCount++;
        Items.Clear();
        foreach (Track track in wanted)
        {
            Items.Add(track);
        }

        if (selected is not null && Items.Contains(selected))
        {
            _viewModel.SelectedTrack = selected;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _viewModel.Tracks.CollectionChanged -= OnTracksChanged;
        _viewModel.PropertyChanged -= OnViewModelChanged;
    }

    private void OnTracksChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.SearchText))
        {
            Refresh();
        }
    }
}
