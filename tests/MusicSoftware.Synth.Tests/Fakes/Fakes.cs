using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Synthesis;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Synth.Presets;
using NAudio.Wave;

namespace MusicSoftware.Synth.Tests.Fakes;

/// <summary>テスト用の偽物の共通サービス一式。</summary>
internal sealed class FakeServices
{
    public FakeDispatcher Dispatcher { get; } = new();
    public FakeDialogs Dialogs { get; } = new();
    public FakeSettings Settings { get; } = new();
    public FakeLogger Logger { get; } = new();
    public FakeStatus Status { get; } = new();
    public FakeAudioOutput AudioOutput { get; } = new();
    public FakeMidiInput MidiInput { get; } = new();
    public MusicSoftware.Audio.Plugins.IVst3Host Vst3Host { get; set; } = MusicSoftware.Audio.Plugins.UnsupportedVst3Host.Instance;

    public ModeContext CreateContext() => new()
    {
        Dispatcher = Dispatcher,
        Dialogs = Dialogs,
        Settings = Settings,
        Logger = Logger,
        Status = Status,
        Navigator = new FakeNavigator(),
        AudioOutput = AudioOutput,
        AudioInput = new FakeAudioInput(),
        MidiInput = MidiInput,
        SynthesizerFactory = new SineSynthesizerFactory(),
        PlaylistSink = new FakePlaylistSink(),
        Vst3Host = Vst3Host,
    };
}

/// <summary>Post をすぐに実行する（または溜めておく）。</summary>
internal sealed class FakeDispatcher : IUiDispatcher
{
    public bool Immediate { get; set; } = true;
    public List<Action> Pending { get; } = new();

    public void Post(Action action)
    {
        if (Immediate)
        {
            action();
        }
        else
        {
            Pending.Add(action);
        }
    }

    public bool CheckAccess() => true;
}

internal sealed class FakeDialogs : IDialogService
{
    public Queue<bool> ConfirmAnswers { get; } = new();
    public List<string> Confirms { get; } = new();
    public List<string> Errors { get; } = new();

    public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => Array.Empty<string>();

    public string? SaveFile(string title, string filter, string defaultFileName) => null;

    public string? PickFolder(string title) => null;

    public bool Confirm(string title, string message)
    {
        Confirms.Add(message);
        return ConfirmAnswers.Count > 0 && ConfirmAnswers.Dequeue();
    }

    public void ShowError(string title, string message) => Errors.Add(message);

    /// <summary>「保存する／保存しない／キャンセル」の答え（空ならキャンセル）</summary>
    public Queue<SaveChoice> SaveAnswers { get; } = new();

    public List<string> SaveQuestions { get; } = new();

    public SaveChoice AskSave(string title, string message)
    {
        SaveQuestions.Add(message);
        return SaveAnswers.Count > 0 ? SaveAnswers.Dequeue() : SaveChoice.Cancel;
    }
}

internal sealed class FakeSettings : ISettingsStore
{
    public Dictionary<string, object> Values { get; } = new();

    public T Load<T>(string section) where T : class, new() =>
        Values.TryGetValue(section, out object? v) && v is T t ? t : new T();

    public void Save<T>(string section, T value) where T : class => Values[section] = value;

    public void Flush()
    {
    }
}

internal sealed class FakeLogger : IAppLogger
{
    public List<string> Messages { get; } = new();

    public void Info(string message) => Messages.Add("I:" + message);

    public void Warn(string message, Exception? ex = null) => Messages.Add("W:" + message);

    public void Error(string message, Exception? ex = null) => Messages.Add("E:" + message);
}

internal sealed class FakeStatus : IStatusReporter
{
    public List<string> Messages { get; } = new();

    public void Report(string message) => Messages.Add(message);
}

internal sealed class FakeNavigator : IModeNavigator
{
    public List<string> SwitchedTo { get; } = new();

    public string CurrentModeId => "synth";

    public void SwitchTo(string modeId) => SwitchedTo.Add(modeId);
}

/// <summary>シーケンサーの代わりにトラックを受け取る。</summary>
internal sealed class FakeTrackSink : ITrackImportSink
{
    public bool Accept { get; set; } = true;
    public bool Succeed { get; set; } = true;
    public List<TrackImportRequest> Requests { get; } = new();

    public bool CanImport(TrackImportKind kind) => Accept && kind == TrackImportKind.Notes;

    public TrackImportResult Import(TrackImportRequest request)
    {
        Requests.Add(request);
        return Succeed ? new TrackImportResult(1, 0, "追加しました") : new TrackImportResult(0, 1, "上限を超えました");
    }
}

internal sealed class FakePlaylistSink : IPlaylistSink
{
    public void Enqueue(IEnumerable<string> filePaths, bool playNow)
    {
    }
}

internal sealed class FakeAudioOutput : IAudioOutput
{
    public bool Fail { get; set; }
    public List<ISampleProvider> Sources { get; } = new();
    public int Removed { get; private set; }

    public WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
    public float MasterVolume { get; set; } = 1;
    public string DeviceName => "テスト";
    public TimeSpan Latency => TimeSpan.Zero;

    public event EventHandler? DeviceChanged
    {
        add { }
        remove { }
    }

    public IDisposable AddSource(ISampleProvider source, string name)
    {
        if (Fail)
        {
            throw new InvalidOperationException("出力なし");
        }

        Sources.Add(source);
        return new Handle(() =>
        {
            Sources.Remove(source);
            Removed++;
        });
    }

    private sealed class Handle(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}

internal sealed class FakeAudioInput : IAudioInput
{
    public bool IsRunning => false;
    public WaveFormat? CurrentFormat => null;

    public event EventHandler<AudioInputEventArgs>? DataAvailable
    {
        add { }
        remove { }
    }

    public event EventHandler<Exception?>? Stopped
    {
        add { }
        remove { }
    }

    public IReadOnlyList<AudioDeviceInfo> GetDevices() => Array.Empty<AudioDeviceInfo>();

    public void Start(string? deviceId, WaveFormat requestedFormat)
    {
    }

    public void Stop()
    {
    }
}

internal sealed class FakeMidiInput : IMidiInput
{
    public string? CurrentDevice { get; set; }

    public event EventHandler<MidiMessage>? MessageReceived;

    public int HandlerCount => MessageReceived?.GetInvocationList().Length ?? 0;

    public event EventHandler<MidiDevicesChangedEventArgs>? DevicesChanged;

    public int DevicesChangedHandlerCount => DevicesChanged?.GetInvocationList().Length ?? 0;

    public void RaiseDevicesChanged() => DevicesChanged?.Invoke(this, new MidiDevicesChangedEventArgs(Array.Empty<string>(), Array.Empty<string>()));

    public IReadOnlyList<string> GetDevices() => Array.Empty<string>();

    public void Open(string? deviceName) => CurrentDevice = deviceName;

    public void Close() => CurrentDevice = null;

    public void Raise(MidiMessage message) => MessageReceived?.Invoke(this, message);
}

/// <summary>メモリ上のファイル。失敗を指定できる。</summary>
internal sealed class FakeFileSystem : IPresetFileSystem
{
    public Dictionary<string, string> Files { get; } = new();
    public bool DirectoryExistsValue { get; set; } = true;
    public Exception? EnumerateError { get; set; }
    public Exception? ReadError { get; set; }
    public Exception? WriteError { get; set; }
    public Exception? DeleteError { get; set; }

    public bool DirectoryExists(string path) => DirectoryExistsValue;

    public IEnumerable<string> EnumerateFiles(string directory, string pattern)
    {
        if (EnumerateError is not null)
        {
            throw EnumerateError;
        }

        return Files.Keys.ToList();
    }

    public bool FileExists(string path) => Files.ContainsKey(path);

    public string ReadAllText(string path) => ReadError is not null ? throw ReadError : Files[path];

    public void WriteAllText(string path, string content)
    {
        if (WriteError is not null)
        {
            throw WriteError;
        }

        Files[path] = content;
    }

    public void CreateDirectory(string path)
    {
    }

    public void DeleteFile(string path)
    {
        if (DeleteError is not null)
        {
            throw DeleteError;
        }

        Files.Remove(path);
    }
}

/// <summary>一時フォルダ（テスト後に消す）。</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "synth-tests-" + Guid.NewGuid().ToString("N"));
    }

    public string Path { get; }

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, true);
        }
    }
}
