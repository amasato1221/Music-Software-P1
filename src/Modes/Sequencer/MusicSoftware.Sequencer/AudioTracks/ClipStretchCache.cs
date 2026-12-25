using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>
/// 曲のテンポに合わせて伸び縮みさせたクリップの音を覚えておく（Issue #166）。
/// 再生では裏で作り（できるまでは null を返し、できたら <see cref="Rendered"/> で知らせる）、書き出しではその場で作る。
/// 同じ音・使い始め・対応なら作り直さない。UI スレッド・裏のスレッド・書き出しのスレッドから呼ばれるため、ロックで守る。
/// </summary>
public sealed class ClipStretchCache
{
    /// <summary>覚えておく数の上限（超えたら全部捨てて覚え直す）</summary>
    public const int MaxEntries = 64;

    private readonly object _lock = new();
    private readonly Dictionary<(AudioClipData Data, string Key), AudioClipData> _cache = new();
    private readonly HashSet<(AudioClipData Data, string Key)> _pending = new();

    /// <summary>裏で作り終えた（裏のスレッドから呼ばれる）</summary>
    public event EventHandler? Rendered;

    /// <summary>裏で作る処理を動かす方法（テストでは同じスレッドで動かす）</summary>
    public Func<Action, Task> Runner { get; set; } = action => Task.Run(action);

    /// <summary>覚えている数</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _cache.Count;
            }
        }
    }

    /// <summary>裏で作っている数</summary>
    public int PendingCount
    {
        get
        {
            lock (_lock)
            {
                return _pending.Count;
            }
        }
    }

    /// <summary>
    /// 覚えていれば返す。なければ裏で作り始めて null を返す（再生用。できたら <see cref="Rendered"/>）。
    /// </summary>
    public StretchedClip? GetOrQueue(AudioClipRegion clip, AudioClipData data, TempoMap map)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(map);
        var key = (data, ClipStretch.KeyOf(data, clip, map));
        lock (_lock)
        {
            if (_cache.TryGetValue(key, out AudioClipData? hit))
            {
                return Wrap(hit, data, clip, map);
            }

            if (!_pending.Add(key))
            {
                return null;
            }
        }

        // クリップの値は UI で変わることがあるため、写しを裏へ渡す
        AudioClipRegion copy = clip.Clone();
        Runner(() =>
        {
            try
            {
                AudioClipData result = ClipStretch.Render(data, copy, map).Data;
                lock (_lock)
                {
                    Store(key, result);
                }
            }
            finally
            {
                // 作れなかったときも、次に頼まれたら作り直せるようにする
                lock (_lock)
                {
                    _pending.Remove(key);
                }
            }

            Rendered?.Invoke(this, EventArgs.Empty);
        });
        return null;
    }

    /// <summary>覚えていれば返し、なければその場で作って覚える（書き出し用）。</summary>
    public StretchedClip GetOrRender(AudioClipRegion clip, AudioClipData data, TempoMap map, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(map);
        var key = (data, ClipStretch.KeyOf(data, clip, map));
        lock (_lock)
        {
            if (_cache.TryGetValue(key, out AudioClipData? hit))
            {
                return Wrap(hit, data, clip, map);
            }
        }

        StretchedClip rendered = ClipStretch.Render(data, clip, map, cancellationToken);
        lock (_lock)
        {
            Store(key, rendered.Data);
        }

        return rendered;
    }

    /// <summary>覚えている音を捨てる。</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _cache.Clear();
        }
    }

    private void Store((AudioClipData Data, string Key) key, AudioClipData result)
    {
        if (_cache.Count >= MaxEntries)
        {
            _cache.Clear();
        }

        _cache[key] = result;
    }

    /// <summary>覚えていた音に、今のフェード・音量を付ける（フェード・音量は伸び縮みの結果に関わらないため鍵に入れない）。</summary>
    private static StretchedClip Wrap(AudioClipData stretched, AudioClipData data, AudioClipRegion clip, TempoMap map) =>
        ReferenceEquals(stretched, data)
            ? new StretchedClip(data, ClipEnvelope.From(clip))
            : ClipStretch.WithEnvelope(stretched, clip, map);
}
