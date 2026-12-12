using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Synthesis;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.Core.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.AudioEdit.Tests.Fakes;

/// <summary>テスト用の偽物の共通サービス一式。</summary>
internal sealed class FakeServices
{
    public FakeDispatcher Dispatcher { get; } = new();
    public FakeDialogs Dialogs { get; } = new();
    public FakeSettings Settings { get; } = new();
    public FakeLogger Logger { get; } = new();
    public FakeStatus Status { get; } = new();
    public FakeAudioOutput AudioOutput { get; } = new();
    public FakeAudioInput AudioInput { get; } = new();
    public FakeMidiInput MidiInput { get; } = new();

    public ModeContext CreateContext() => new()
    {
        Dispatcher = Dispatcher,
        Dialogs = Dialogs,
        Settings = Settings,
        Logger = Logger,
        Status = Status,
        Navigator = new FakeNavigator(),
        AudioOutput = AudioOutput,
        AudioInput = AudioInput,
        MidiInput = MidiInput,
        SynthesizerFactory = new SineSynthesizerFactory(),
        PlaylistSink = new FakePlaylistSink(),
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

    public void RunPending()
    {
        foreach (Action a in Pending.ToArray())
        {
            a();
        }

        Pending.Clear();
    }
}

internal sealed class FakeDialogs : IDialogService
{
    public Queue<bool> ConfirmAnswers { get; } = new();
    public List<string> Confirms { get; } = new();
    public List<string> Errors { get; } = new();
    public List<string> OpenResult { get; } = new();

    public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => OpenResult.ToArray();

    public string? SaveResult { get; set; }

    public string? LastSaveDefaultName { get; private set; }

    public string? SaveFile(string title, string filter, string defaultFileName)
    {
        LastSaveDefaultName = defaultFileName;
        return SaveResult;
    }

    public string? PickFolder(string title) => null;

    public bool Confirm(string title, string message)
    {
        Confirms.Add(message);
        return ConfirmAnswers.Count > 0 && ConfirmAnswers.Dequeue();
    }

    public void ShowError(string title, string message) => Errors.Add(message);

    /// <summary>3択の確認の答え（空なら Confirm の答えで「はい」＝保存しない、「いいえ」＝キャンセル）</summary>
    public Queue<SaveChoice> SaveAnswers { get; } = new();

    /// <summary>3択の確認で出したメッセージ</summary>
    public List<string> SaveQuestions { get; } = new();

    public SaveChoice AskSave(string title, string message)
    {
        if (SaveAnswers.Count == 0)
        {
            return Confirm(title, message) ? SaveChoice.DontSave : SaveChoice.Cancel;
        }

        SaveQuestions.Add(message);
        return SaveAnswers.Dequeue();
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
    public string CurrentModeId => "audioedit";

    public void SwitchTo(string modeId)
    {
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
    /// <summary>出力先を開いているか（false で「スピーカー未選択」を再現する）</summary>
    public bool IsDeviceOpen { get; set; } = true;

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

/// <summary>録音デバイスの偽物。入力を流したり、失敗させたりできる。</summary>
internal sealed class FakeAudioInput : IAudioInput
{
    public event EventHandler<AudioInputEventArgs>? DataAvailable;

    public event EventHandler<Exception?>? Stopped;

    public bool IsRunning { get; set; }

    public WaveFormat? CurrentFormat { get; set; }

    /// <summary>Start で使う形式（null なら要求どおり）</summary>
    public WaveFormat? ActualFormat { get; set; }

    public Exception? StartError { get; set; }

    /// <summary>true なら開始後も形式を null のままにする</summary>
    public bool FormatUnknown { get; set; }

    public Exception? StopError { get; set; }

    public int StopCount { get; private set; }

    public int HandlerCount => DataAvailable?.GetInvocationList().Length ?? 0;

    public IReadOnlyList<AudioDeviceInfo> GetDevices() => Array.Empty<AudioDeviceInfo>();

    public void Start(string? deviceId, WaveFormat requestedFormat)
    {
        if (StartError is not null)
        {
            throw StartError;
        }

        IsRunning = true;
        CurrentFormat = FormatUnknown ? null : ActualFormat ?? requestedFormat;
    }

    public void Stop()
    {
        StopCount++;
        IsRunning = false;
        CurrentFormat = null;
        if (StopError is not null)
        {
            throw StopError;
        }
    }

    public void Feed(float[] samples) => DataAvailable?.Invoke(this, new AudioInputEventArgs(samples, samples.Length));

    public void RaiseStopped(Exception? error) => Stopped?.Invoke(this, error);
}

internal sealed class FakeMidiInput : IMidiInput
{
    public string? CurrentDevice { get; set; }

    public event EventHandler<MidiMessage>? MessageReceived;

    public int HandlerCount => MessageReceived?.GetInvocationList().Length ?? 0;

    public IReadOnlyList<string> GetDevices() => Array.Empty<string>();

    public void Open(string? deviceName) => CurrentDevice = deviceName;

    public void Close() => CurrentDevice = null;

    public void Raise(MidiMessage message) => MessageReceived?.Invoke(this, message);
}

/// <summary>パスに応じて音を返す、または例外を投げる読み込み。</summary>
internal sealed class FakeDecoder : IAudioClipDecoder
{
    public Dictionary<string, AudioClip> Clips { get; } = new();

    public string DialogFilter => "テスト|*.*";

    public AudioClip Decode(string path) => Clips.TryGetValue(path, out AudioClip? c) ? c : throw new IOException("読めません");
}

/// <summary>編集ページの偽物。未確定の編集の有無と、作る音を外から決められる。</summary>
internal sealed class FakePage : ObservableObject, IAudioEditPage
{
    private bool _pending;

    public string Title { get; set; } = "偽ページ";

    public bool HasPendingEdits
    {
        get => _pending;
        set => SetProperty(ref _pending, value);
    }

    public List<AudioClip?> Loaded { get; } = new();

    /// <summary>作る音（null なら元の音をそのまま返す）</summary>
    public Func<AudioClip, AudioClip>? Render { get; set; }

    public void Load(AudioClip? clip)
    {
        Loaded.Add(clip);
        HasPendingEdits = false;
    }

    public Func<AudioClip, AudioClip> CreateRenderer()
    {
        Func<AudioClip, AudioClip>? render = Render;
        return clip => render is null ? clip : render(clip);
    }

    public void RaiseOther() => OnPropertyChanged("Other");
}

/// <summary>一時フォルダ（テスト後に消す）。</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "audioedit-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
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

/// <summary>テスト用の音を作る。</summary>
internal static class TestClips
{
    /// <summary>一定値の音（48kHz、左右同じ）。</summary>
    public static AudioClip Constant(int frames, float value)
    {
        var data = new float[frames];
        Array.Fill(data, value);
        return AudioClip.FromInterleaved(data, 1, AudioClip.SampleRate);
    }

    /// <summary>フレーム番号×scale の値の音。</summary>
    public static AudioClip Ramp(int frames, float scale)
    {
        var data = new float[frames];
        for (int i = 0; i < frames; i++)
        {
            data[i] = i * scale;
        }

        return AudioClip.FromInterleaved(data, 1, AudioClip.SampleRate);
    }
}
