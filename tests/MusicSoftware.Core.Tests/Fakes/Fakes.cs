using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;

namespace MusicSoftware.Core.Tests.Fakes;

/// <summary>時刻を自由に進められる TimeProvider。</summary>
public sealed class FakeTimeProvider : TimeProvider
{
    public FakeTimeProvider(DateTimeOffset now) => Now = now;

    public DateTimeOffset Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public void Advance(TimeSpan span) => Now += span;
}

/// <summary>その場で実行するディスパッチャー。</summary>
public sealed class ImmediateDispatcher : IUiDispatcher
{
    public int PostCount { get; private set; }

    public void Post(Action action)
    {
        PostCount++;
        action();
    }

    public bool CheckAccess() => true;
}

/// <summary>メッセージを記録するログ。</summary>
public sealed class RecordingLogger : IAppLogger
{
    public List<string> Messages { get; } = new();

    public void Info(string message) => Messages.Add("INFO " + message);

    public void Warn(string message, Exception? ex = null) => Messages.Add("WARN " + message);

    public void Error(string message, Exception? ex = null) => Messages.Add("ERROR " + message);
}

/// <summary>ステータス表示を記録する。</summary>
public sealed class RecordingStatus : IStatusReporter
{
    public List<string> Messages { get; } = new();

    public void Report(string message) => Messages.Add(message);
}

/// <summary>プレイリストへの追加を記録する。</summary>
public sealed class RecordingSink : IPlaylistSink
{
    public List<(string[] Files, bool PlayNow)> Calls { get; } = new();

    public void Enqueue(IEnumerable<string> filePaths, bool playNow) => Calls.Add((filePaths.ToArray(), playNow));
}

/// <summary>メモリ上の設定。</summary>
public sealed class MemorySettingsStore : ISettingsStore
{
    public Dictionary<string, object> Sections { get; } = new();

    public int FlushCount { get; private set; }

    public T Load<T>(string section) where T : class, new() =>
        Sections.TryGetValue(section, out object? value) && value is T t ? t : new T();

    public void Save<T>(string section, T value) where T : class => Sections[section] = value;

    public void Flush() => FlushCount++;
}

/// <summary>動作を記録するモード。</summary>
public sealed class FakeMode : IModeModule
{
    public FakeMode(string id, int order) { Id = id; Order = order; }

    public string Id { get; }
    public string DisplayName => "名前" + Id;
    public string Description => "説明" + Id;
    public int Order { get; }
    public bool IsAvailable => true;
    public object ViewModel { get; } = new object();
    public List<string> Calls { get; } = new();
    public bool CanClose { get; set; } = true;
    public Exception? CanCloseException { get; set; }
    public Func<KeyInput, bool> KeyHandler { get; set; } = _ => false;
    public bool ThrowOnSave { get; set; }
    public bool ThrowOnDispose { get; set; }

    public void OnActivated() => Calls.Add("Activated");
    public void OnDeactivated() => Calls.Add("Deactivated");
    public bool HandleKey(KeyInput key) { Calls.Add("Key:" + key.Key); return KeyHandler(key); }
    public Task<bool> CanCloseAsync() => CanCloseException is null ? Task.FromResult(CanClose) : Task.FromException<bool>(CanCloseException);

    public void SaveState()
    {
        Calls.Add("Save");
        if (ThrowOnSave) throw new InvalidOperationException("保存失敗");
    }

    public void Dispose()
    {
        Calls.Add("Dispose");
        if (ThrowOnDispose) throw new InvalidOperationException("解放失敗");
    }
}

/// <summary>動作を自由に決められる更新クライアント。</summary>
public sealed class FakeUpdateClient : IUpdateClient
{
    public bool IsInstalled { get; set; } = true;
    public string? CurrentVersion { get; set; } = "0.1.0";
    public UpdateCheckResult? Result { get; set; }
    public Exception? CheckException { get; set; }
    public Exception? DownloadException { get; set; }
    public int[] ProgressSteps { get; set; } = { 10, 50, 120 };
    public TaskCompletionSource? CheckGate { get; set; }
    public int CheckCount { get; private set; }
    public int ApplyAndRestartCount { get; private set; }
    public int ApplyOnExitCount { get; private set; }
    public bool? LastApplyOnExitRestart { get; private set; }

    public async Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        CheckCount++;
        if (CheckGate is not null) await CheckGate.Task;
        cancellationToken.ThrowIfCancellationRequested();
        if (CheckException is not null) throw CheckException;
        return Result;
    }

    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken)
    {
        foreach (int p in ProgressSteps) progress(p);
        cancellationToken.ThrowIfCancellationRequested();
        if (DownloadException is not null) throw DownloadException;
        return Task.CompletedTask;
    }

    public void ApplyAndRestart() => ApplyAndRestartCount++;

    public void ApplyOnExit(bool restart)
    {
        ApplyOnExitCount++;
        LastApplyOnExitRestart = restart;
    }
}

/// <summary>元に戻す・やり直しに対応したモード。</summary>
public sealed class FakeUndoableMode(string id, int order) : IModeModule, MusicSoftware.Core.Modes.IUndoableMode
{
    private readonly FakeMode _inner = new(id, order);

    public MusicSoftware.Core.Editing.UndoHistory History { get; } = new();

    public string Id => _inner.Id;
    public string DisplayName => _inner.DisplayName;
    public string Description => _inner.Description;
    public int Order => _inner.Order;
    public bool IsAvailable => true;
    public object ViewModel => _inner.ViewModel;
    public List<string> Calls => _inner.Calls;
    public Func<KeyInput, bool> KeyHandler { get => _inner.KeyHandler; set => _inner.KeyHandler = value; }
    public void OnActivated() => _inner.OnActivated();
    public void OnDeactivated() => _inner.OnDeactivated();
    public bool HandleKey(KeyInput key) => _inner.HandleKey(key);
    public Task<bool> CanCloseAsync() => _inner.CanCloseAsync();
    public void SaveState() => _inner.SaveState();
    public void Dispose() => _inner.Dispose();
}
