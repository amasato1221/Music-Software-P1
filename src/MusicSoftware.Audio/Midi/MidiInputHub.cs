using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;

namespace MusicSoftware.Audio.Midi;

/// <summary>
/// 複数の MIDI 入力デバイスを束ねる受け口（詳細設計書 2.27、Issue #175）。
/// OS ごとの「1台だけ開ける」部品をデバイスごとに作り、届いたメッセージを1つにまとめて渡す。
/// <see cref="StartWatching"/> で一定間隔ごとにデバイスの一覧を確かめ、つないだデバイスを開き、外れたデバイスを閉じる。
/// </summary>
/// <remarks>
/// <see cref="Open"/> に null を渡すと「つながっているすべてのデバイス」を使い、名前を渡すとそのデバイスだけを使う。
/// 開けなかったデバイス（他のアプリが使っている等）は、一覧から消えるか <see cref="Open"/> が呼ばれるまで開き直さない（ログが増え続けないように）。
/// 同じ名前のデバイスが2台あるときは1台だけを使う（OS の部品が名前で開くため）。
/// </remarks>
public sealed class MidiInputHub : IMidiInputDevice
{
    private readonly Func<IMidiInputDevice> _factory;
    private readonly IAppLogger _logger;
    private readonly IMidiInputDevice _lister;
    private readonly object _lock = new();
    private readonly List<KeyValuePair<string, IMidiInputDevice>> _open = new();
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
    private string? _target;
    private bool _active;
    private bool _disposed;
    private Timer? _timer;
    private int _refreshing;

    /// <summary>作成する（デバイスはまだ開かない）。</summary>
    /// <param name="factory">1台用の MIDI 入力を作る（デバイスごとに1回ずつ呼ぶ。一覧を取る用にも1つ作る）</param>
    /// <param name="logger">ログ</param>
    public MidiInputHub(Func<IMidiInputDevice> factory, IAppLogger logger)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _lister = factory() ?? throw new ArgumentException("MIDI 入力を作れませんでした", nameof(factory));
    }

    /// <inheritdoc />
    public event EventHandler<MidiMessage>? MessageReceived;

    /// <inheritdoc />
    public event EventHandler<MidiDevicesChangedEventArgs>? DevicesChanged;

    /// <inheritdoc />
    public string? CurrentDevice
    {
        get
        {
            lock (_lock)
            {
                return _open.Count == 0 ? null : string.Join("、", _open.Select(p => p.Key));
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> OpenDevices
    {
        get
        {
            lock (_lock)
            {
                return _open.Select(p => p.Key).ToList();
            }
        }
    }

    /// <summary>使うデバイスの指定（null はすべてのデバイス）</summary>
    public string? Target
    {
        get
        {
            lock (_lock)
            {
                return _target;
            }
        }
    }

    /// <summary>見張りを動かしているか</summary>
    public bool IsWatching
    {
        get
        {
            lock (_lock)
            {
                return _timer is not null;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetDevices() => TryGetDevices() ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>
    /// 使うデバイスを決めて開く。null ならつながっているすべてのデバイス、名前ならそのデバイスだけ。
    /// 指定したデバイスが今つながっていなくても、つないだときに開く。
    /// </summary>
    /// <param name="deviceName">デバイス名（null はすべて）</param>
    public void Open(string? deviceName)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _target = deviceName;
            _active = true;
            // 選び直したときは、前に開けなかったデバイスももう一度試す
            _failed.Clear();
        }

        Refresh();
    }

    /// <inheritdoc />
    public void Close()
    {
        List<string> removed;
        lock (_lock)
        {
            _active = false;
            removed = CloseAllInternal();
        }

        RaiseChanged(Array.Empty<string>(), removed);
    }

    /// <summary>
    /// デバイスの一覧を確かめ、つないだデバイスを開き、外れたデバイスを閉じる（見張りのタイマーからも呼ぶ）。
    /// </summary>
    /// <returns>開いているデバイスが変わった場合 true</returns>
    public bool Refresh()
    {
        var added = new List<string>();
        var removed = new List<string>();
        lock (_lock)
        {
            if (_disposed || !_active)
            {
                return false;
            }

            // 一覧を取れなかったときは、開いている機器を閉じずに次の確認を待つ
            if (TryGetDevices() is not { } devices)
            {
                return false;
            }

            List<string> desired = _target is null
                ? devices.ToList()
                : devices.Contains(_target, StringComparer.Ordinal) ? new List<string> { _target } : new List<string>();

            // 一覧から消えたデバイスは、つなぎ直したときにもう一度試す
            _failed.RemoveWhere(name => !devices.Contains(name, StringComparer.Ordinal));

            for (int i = _open.Count - 1; i >= 0; i--)
            {
                if (!desired.Contains(_open[i].Key, StringComparer.Ordinal))
                {
                    removed.Insert(0, _open[i].Key);
                    CloseChild(_open[i].Value);
                    _open.RemoveAt(i);
                }
            }

            foreach (string name in desired)
            {
                if (_failed.Contains(name) || _open.Exists(p => p.Key == name))
                {
                    continue;
                }

                if (OpenChild(name) is { } child)
                {
                    _open.Add(new KeyValuePair<string, IMidiInputDevice>(name, child));
                    added.Add(name);
                }
                else
                {
                    _failed.Add(name);
                }
            }
        }

        return RaiseChanged(added, removed);
    }

    /// <summary>一定間隔でデバイスの一覧を確かめ始める（2回目以降は間隔を変える）。</summary>
    /// <param name="interval">確かめる間隔</param>
    public void StartWatching(TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), "間隔は 0 より大きくしてください");
        }

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _timer?.Dispose();
            _timer = new Timer(_ => RefreshFromTimer(), null, interval, interval);
        }
    }

    /// <summary>見張りを止める。</summary>
    public void StopWatching()
    {
        lock (_lock)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _timer?.Dispose();
            _timer = null;
            _active = false;
            CloseAllInternal();
            CloseChild(_lister);
        }
    }

    /// <summary>タイマーから呼ぶ。前回の確認が終わっていなければ飛ばし、例外はログに残して見張りを続ける。</summary>
    internal void RefreshFromTimer()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1)
        {
            return;
        }

        try
        {
            Refresh();
        }
        catch (Exception ex)
        {
            _logger.Warn("MIDI 入力デバイスの確認に失敗しました", ex);
        }
        finally
        {
            Volatile.Write(ref _refreshing, 0);
        }
    }

    private List<string>? TryGetDevices()
    {
        try
        {
            // 同じ名前は1つにまとめる（名前で開くため、2台目は開けない）
            return _lister.GetDevices().Distinct(StringComparer.Ordinal).ToList();
        }
        catch (Exception ex)
        {
            // 抜き差しの最中などに OS が失敗を返すことがある。次の確認でまた取り直す
            _logger.Warn("MIDI 入力デバイスの一覧を取得できませんでした", ex);
            return null;
        }
    }

    private IMidiInputDevice? OpenChild(string name)
    {
        IMidiInputDevice? child = null;
        try
        {
            child = _factory();
            child.MessageReceived += OnChildMessage;
            child.Open(name);
            if (child.CurrentDevice is not null)
            {
                return child;
            }
        }
        catch (Exception ex)
        {
            _logger.Warn($"MIDI 入力デバイスを開けませんでした: {name}", ex);
        }

        // 開けなかった（他のアプリが使っている等。OS の部品がログを残す）
        if (child is not null)
        {
            child.MessageReceived -= OnChildMessage;
            CloseChild(child);
        }

        return null;
    }

    private void CloseChild(IMidiInputDevice child)
    {
        child.MessageReceived -= OnChildMessage;
        try
        {
            // 抜いた後のデバイスは閉じるときに OS が失敗を返すことがあるが、もう使わないので続ける
            child.Dispose();
        }
        catch (Exception ex)
        {
            _logger.Warn("MIDI 入力デバイスを閉じるときに失敗しました", ex);
        }
    }

    private List<string> CloseAllInternal()
    {
        var removed = new List<string>(_open.Count);
        foreach (KeyValuePair<string, IMidiInputDevice> pair in _open)
        {
            removed.Add(pair.Key);
            CloseChild(pair.Value);
        }

        _open.Clear();
        return removed;
    }

    private bool RaiseChanged(IReadOnlyList<string> added, IReadOnlyList<string> removed)
    {
        if (added.Count == 0 && removed.Count == 0)
        {
            return false;
        }

        DevicesChanged?.Invoke(this, new MidiDevicesChangedEventArgs(added, removed));
        return true;
    }

    private void OnChildMessage(object? sender, MidiMessage message) => MessageReceived?.Invoke(this, message);
}
