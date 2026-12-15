using System.Collections.ObjectModel;
using MusicSoftware.Player.Models;

namespace MusicSoftware.Player.Playlist;

/// <summary>
/// プレイリスト（曲の並び・現在の曲・シャッフル・リピート）を管理する。
/// UI スレッドからだけ呼ぶこと。
/// </summary>
public sealed class PlaylistManager
{
    private readonly Random _random;
    private readonly List<Track> _shuffleOrder = new();
    private Track? _current;
    private bool _shuffle;

    /// <summary>作成する。</summary>
    /// <param name="random">シャッフルに使う乱数（テストでは種を固定したものを渡す）</param>
    public PlaylistManager(Random random)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    /// <summary>現在の曲が変わった（同じ曲を繰り返すときも発生する）。</summary>
    public event EventHandler? CurrentChanged;

    /// <summary>曲の一覧（表示の並び順）</summary>
    public ObservableCollection<Track> Tracks { get; } = new();

    /// <summary>現在の曲（なければ null）</summary>
    public Track? Current => _current;

    /// <summary>現在の曲の位置（なければ -1）</summary>
    public int CurrentIndex => _current is null ? -1 : Tracks.IndexOf(_current);

    /// <summary>リピートの種類</summary>
    public RepeatMode Repeat { get; set; }

    /// <summary>シャッフル。切り替えると並びを作り直し、現在の曲を並びの先頭に置く。</summary>
    public bool Shuffle
    {
        get => _shuffle;
        set
        {
            if (_shuffle == value)
            {
                return;
            }

            _shuffle = value;
            _shuffleOrder.Clear();
            if (value)
            {
                RebuildShuffleOrder();
            }
        }
    }

    /// <summary>再生する順番（シャッフル中はシャッフルの並び）</summary>
    public IReadOnlyList<Track> PlayOrder => _shuffle ? _shuffleOrder : Tracks;

    /// <summary>曲を末尾に追加する。シャッフル中は、まだ再生していない部分のどこかに入れる。</summary>
    /// <returns>最初に追加した曲の位置（追加なしなら -1）</returns>
    public int Add(IEnumerable<Track> tracks)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        int first = -1;
        foreach (Track track in tracks)
        {
            if (first < 0)
            {
                first = Tracks.Count;
            }

            Tracks.Add(track);
            if (_shuffle)
            {
                int start = _current is null ? 0 : _shuffleOrder.IndexOf(_current) + 1;
                _shuffleOrder.Insert(_random.Next(start, _shuffleOrder.Count + 1), track);
            }
        }

        return first;
    }

    /// <summary>曲を削除する。現在の曲を削除した場合は「曲なし」状態になる。</summary>
    /// <returns>削除した場合 true（位置が範囲外なら false）</returns>
    public bool RemoveAt(int index)
    {
        if (!IsValid(index))
        {
            return false;
        }

        Track track = Tracks[index];
        Tracks.RemoveAt(index);
        _shuffleOrder.Remove(track);
        if (ReferenceEquals(track, _current))
        {
            SetCurrent(null);
        }

        return true;
    }

    /// <summary>曲を同じ位置で別の曲に置き換える（見つからない曲の場所を選び直したとき）。現在の曲なら新しい曲を現在の曲にする。</summary>
    /// <returns>置き換えた場合 true（位置が範囲外なら false）</returns>
    public bool Replace(int index, Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (!IsValid(index))
        {
            return false;
        }

        Track old = Tracks[index];
        Tracks[index] = track;
        int order = _shuffleOrder.IndexOf(old);
        if (order >= 0)
        {
            _shuffleOrder[order] = track;
        }

        if (ReferenceEquals(old, _current))
        {
            SetCurrent(track);
        }

        return true;
    }

    /// <summary>全曲を削除する。</summary>
    public void Clear()
    {
        Tracks.Clear();
        _shuffleOrder.Clear();
        SetCurrent(null);
    }

    /// <summary>曲の位置を移動する（ドラッグ＆ドロップ・上へ・下へ）。</summary>
    /// <returns>移動した場合 true（位置が範囲外なら false）</returns>
    public bool Move(int from, int to)
    {
        if (!IsValid(from) || !IsValid(to))
        {
            return false;
        }

        if (from != to)
        {
            Tracks.Move(from, to);
        }

        return true;
    }

    /// <summary>並べ替える（同じ値の曲は元の順番を保つ）。</summary>
    public void Sort(IComparer<Track> comparer, bool descending)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        List<Track> sorted = descending
            ? Tracks.OrderByDescending(t => t, comparer).ToList()
            : Tracks.OrderBy(t => t, comparer).ToList();
        for (int i = 0; i < sorted.Count; i++)
        {
            int old = Tracks.IndexOf(sorted[i]);
            if (old != i)
            {
                Tracks.Move(old, i);
            }
        }
    }

    /// <summary>
    /// 曲の並びを丸ごと置き換える（元に戻す・やり直し用、Issue #171）。
    /// 現在の曲が新しい並びにあればそのまま、なければ「曲なし」にする。シャッフル中は並びを作り直す。
    /// </summary>
    /// <returns>現在の曲が残った（または元から曲なし）なら true。現在の曲がなくなったら false</returns>
    public bool RestoreOrder(IReadOnlyList<Track> tracks)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        Tracks.Clear();
        foreach (Track track in tracks)
        {
            Tracks.Add(track);
        }

        bool currentKept = _current is null || Tracks.Contains(_current);
        if (!currentKept)
        {
            SetCurrent(null);
        }

        if (_shuffle)
        {
            RebuildShuffleOrder();
        }

        return currentKept;
    }

    /// <summary>指定した曲を現在の曲にする。</summary>
    /// <returns>位置が正しければ true</returns>
    public bool Select(int index)
    {
        if (!IsValid(index))
        {
            return false;
        }

        SetCurrent(Tracks[index]);
        return true;
    }

    /// <summary>再生順の最初の曲の位置（曲がなければ -1）。</summary>
    public int FirstIndex() => Tracks.Count == 0 ? -1 : Tracks.IndexOf(PlayOrder[0]);

    /// <summary>
    /// 次の曲へ進む。
    /// 自動（曲の終わり）で1曲リピートかつ現在の曲がある → 同じ曲。次がある → 次。
    /// 最後の曲で「リピートなし」→ 進まない（false）。それ以外 → 先頭へ（シャッフル中は並びを作り直し、直前の曲を避ける）。
    /// </summary>
    /// <param name="userRequested">ボタン・キー操作なら true、曲の終わりによる自動なら false</param>
    /// <returns>次の曲が決まった場合 true（停止すべき場合 false）</returns>
    public bool MoveNext(bool userRequested)
    {
        if (!userRequested && Repeat == RepeatMode.One && _current is not null)
        {
            SetCurrent(_current);
            return true;
        }

        if (Tracks.Count == 0)
        {
            return false;
        }

        if (_current is null)
        {
            SetCurrent(PlayOrder[0]);
            return true;
        }

        int position = IndexInOrder(_current);
        if (position + 1 < PlayOrder.Count)
        {
            SetCurrent(PlayOrder[position + 1]);
            return true;
        }

        if (Repeat == RepeatMode.None)
        {
            return false;
        }

        if (_shuffle)
        {
            Track previous = _current;
            _current = null;
            RebuildShuffleOrder();
            if (_shuffleOrder.Count > 1 && ReferenceEquals(_shuffleOrder[0], previous))
            {
                // 直前の曲が続かないよう、先頭を別の曲と入れ替える
                int swap = _random.Next(1, _shuffleOrder.Count);
                (_shuffleOrder[0], _shuffleOrder[swap]) = (_shuffleOrder[swap], _shuffleOrder[0]);
            }

            _current = previous;
        }

        SetCurrent(PlayOrder[0]);
        return true;
    }

    /// <summary>
    /// 前の曲へ戻る。前がある → 前。先頭で「全曲」リピート → 末尾。それ以外 → 戻らない（false）。
    /// （再生位置が3秒を超えていれば曲の先頭へ戻す判断は呼び出し側で行う）
    /// </summary>
    public bool MovePrevious()
    {
        if (_current is null)
        {
            return false;
        }

        int position = IndexInOrder(_current);
        if (position > 0)
        {
            SetCurrent(PlayOrder[position - 1]);
            return true;
        }

        if (Repeat == RepeatMode.All)
        {
            SetCurrent(PlayOrder[^1]);
            return true;
        }

        return false;
    }

    private int IndexInOrder(Track track) => _shuffle ? _shuffleOrder.IndexOf(track) : Tracks.IndexOf(track);

    private bool IsValid(int index) => index >= 0 && index < Tracks.Count;

    private void SetCurrent(Track? track)
    {
        if (_current is not null)
        {
            _current.IsCurrent = false;
        }

        _current = track;
        if (track is not null)
        {
            track.IsCurrent = true;
        }

        CurrentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>シャッフルの並びを作り直す（現在の曲は先頭）。</summary>
    private void RebuildShuffleOrder()
    {
        _shuffleOrder.Clear();
        _shuffleOrder.AddRange(Tracks.Where(t => !ReferenceEquals(t, _current)));

        // フィッシャー–イェーツのシャッフル
        for (int i = _shuffleOrder.Count - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (_shuffleOrder[i], _shuffleOrder[j]) = (_shuffleOrder[j], _shuffleOrder[i]);
        }

        if (_current is not null)
        {
            _shuffleOrder.Insert(0, _current);
        }
    }
}
