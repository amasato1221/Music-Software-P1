using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests.Fakes;

/// <summary>呼ばれた操作を記録する偽の楽器。鳴っているノートの数 × Level を出力する。</summary>
public sealed class FakeSynth : ISynthesizer
{
    private readonly object _lock = new();

    public FakeSynth(string? preset = null)
    {
        PresetName = preset ?? "既定";
    }

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    public List<string> Log { get; } = new();

    public HashSet<int> On { get; } = new();

    public float Level { get; set; } = 0.1f;

    public bool Disposed { get; private set; }

    public string PresetName { get; private set; }

    public IReadOnlyList<string> PresetNames { get; } = new[] { "既定", "ピアノ", "ベース" };

    public float PitchBend { get; private set; }

    public Dictionary<int, float> Controls { get; } = new();

    public long FramesRead { get; private set; }

    public void NoteOn(int note, float velocity)
    {
        lock (_lock)
        {
            Log.Add($"on {note} {velocity:0.00}");
            On.Add(note);
        }
    }

    public void NoteOff(int note)
    {
        lock (_lock)
        {
            Log.Add($"off {note}");
            On.Remove(note);
        }
    }

    public void AllNotesOff()
    {
        lock (_lock)
        {
            Log.Add("alloff");
            On.Clear();
        }
    }

    public void SetPitchBend(float semitones) => PitchBend = semitones;

    public void SetControl(int controller, float value) => Controls[controller] = value;

    public void LoadPreset(string presetName) => PresetName = presetName;

    public int Read(Span<float> buffer)
    {
        float v;
        lock (_lock)
        {
            v = On.Count * Level;
        }

        buffer.Fill(v);
        FramesRead += buffer.Length / 2;
        return buffer.Length;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>偽の楽器を作る。</summary>
public sealed class FakeSynthFactory : ISynthesizerFactory
{
    public List<FakeSynth> Created { get; } = new();

    public List<string?> Presets { get; } = new();

    public ISynthesizer Create(string? presetName = null)
    {
        var synth = new FakeSynth(presetName);
        lock (Created)
        {
            Created.Add(synth);
            Presets.Add(presetName);
        }

        return synth;
    }
}

public sealed class FakeAudioOutput : IAudioOutput
{
    /// <summary>出力先を開いているか（false で「スピーカー未選択」を再現する）</summary>
    public bool IsDeviceOpen { get; set; } = true;

    public List<ISampleProvider> Sources { get; } = new();

    public WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    public float MasterVolume { get; set; } = 1;

    public string DeviceName => "偽";

    public TimeSpan Latency => TimeSpan.Zero;

    public event EventHandler? DeviceChanged
    {
        add { }
        remove { }
    }

    public IDisposable AddSource(ISampleProvider source, string name)
    {
        Sources.Add(source);
        return new Remover(() => Sources.Remove(source));
    }

    private sealed class Remover(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}

/// <summary>空き容量を決めておける調べ方（聞かれた場所を覚える）。</summary>
public sealed class FakeFreeSpace : MusicSoftware.Core.DataStorage.IFreeSpaceProbe
{
    public long? Free { get; set; }

    public List<string> Paths { get; } = new();

    public long? FreeBytes(string path)
    {
        Paths.Add(path);
        return Free;
    }
}

public sealed class FakeDialogs : IDialogService
{
    public Queue<IReadOnlyList<string>> OpenResults { get; } = new();

    public Queue<string?> SaveResults { get; } = new();

    public Queue<bool> ConfirmResults { get; } = new();

    public List<string> Confirms { get; } = new();

    public List<string> Errors { get; } = new();

    public List<string> SaveFilters { get; } = new();

    public List<string> SaveDefaultNames { get; } = new();

    public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) =>
        OpenResults.Count > 0 ? OpenResults.Dequeue() : Array.Empty<string>();

    public string? SaveFile(string title, string filter, string defaultFileName)
    {
        SaveFilters.Add(filter);
        SaveDefaultNames.Add(defaultFileName);
        return SaveResults.Count > 0 ? SaveResults.Dequeue() : null;
    }

    public Queue<string?> FolderResults { get; } = new();

    public string? PickFolder(string title) => FolderResults.Count > 0 ? FolderResults.Dequeue() : null;

    public bool Confirm(string title, string message)
    {
        Confirms.Add(message);
        return ConfirmResults.Count > 0 && ConfirmResults.Dequeue();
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

public sealed class FakeSettings : ISettingsStore
{
    public Dictionary<string, object> Values { get; } = new();

    public T Load<T>(string section)
        where T : class, new() => Values.TryGetValue(section, out object? v) ? (T)v : new T();

    public void Save<T>(string section, T value)
        where T : class => Values[section] = value;

    public void Flush()
    {
    }
}

public sealed class FakeStatus : IStatusReporter
{
    public List<string> Messages { get; } = new();

    public void Report(string message) => Messages.Add(message);
}

public sealed class FakeLogger : IAppLogger
{
    public List<string> Lines { get; } = new();

    public void Info(string message) => Lines.Add("I " + message);

    public void Warn(string message, Exception? ex = null) => Lines.Add("W " + message);

    public void Error(string message, Exception? ex = null) => Lines.Add("E " + message);
}

public sealed class FakeNavigator : IModeNavigator
{
    public string CurrentModeId { get; private set; } = "sequencer";

    public void SwitchTo(string modeId) => CurrentModeId = modeId;
}

public sealed class FakePlaylistSink : IPlaylistSink
{
    public List<(string[] Files, bool PlayNow)> Calls { get; } = new();

    public void Enqueue(IEnumerable<string> filePaths, bool playNow) => Calls.Add((filePaths.ToArray(), playNow));
}

/// <summary>すぐに実行する偽の Dispatcher（UI スレッドの代わり）。</summary>
public sealed class FakeDispatcher : IUiDispatcher
{
    public int Posted { get; private set; }

    public void Post(Action action)
    {
        Posted++;
        action();
    }

    public bool CheckAccess() => true;
}

public sealed class FakeMidiInput : IMidiInput
{
    public event EventHandler<MidiMessage>? MessageReceived;

    public string? CurrentDevice => null;

    public int SubscriberCount => MessageReceived?.GetInvocationList().Length ?? 0;

    public IReadOnlyList<string> GetDevices() => Array.Empty<string>();

    public void Open(string? deviceName)
    {
    }

    public void Close()
    {
    }

    public void Raise(MidiMessage message) => MessageReceived?.Invoke(this, message);
}

/// <summary>偽の録音デバイス（音声トラックへの録音のテスト用）。</summary>
public sealed class FakeAudioInput : IAudioInput
{
    public event EventHandler<AudioInputEventArgs>? DataAvailable;

    public event EventHandler<Exception?>? Stopped;

    public List<AudioDeviceInfo> Devices { get; } = new();

    public Exception? DevicesError { get; set; }

    public Exception? StartError { get; set; }

    public List<(string? DeviceId, WaveFormat Format)> Starts { get; } = new();

    public int StopCount { get; private set; }

    /// <summary>Start で実際に開く形式を変えたいとき（null なら頼まれたとおり）</summary>
    public WaveFormat? ForcedFormat { get; set; }

    public bool IsRunning { get; private set; }

    public WaveFormat? CurrentFormat { get; set; }

    public int DataSubscribers => DataAvailable?.GetInvocationList().Length ?? 0;

    public IReadOnlyList<AudioDeviceInfo> GetDevices() => DevicesError is null ? Devices : throw DevicesError;

    public void Start(string? deviceId, WaveFormat requestedFormat)
    {
        if (StartError is not null)
        {
            throw StartError;
        }

        Starts.Add((deviceId, requestedFormat));
        IsRunning = true;
        CurrentFormat = KeepFormatNull ? null : ForcedFormat ?? requestedFormat;
    }

    /// <summary>Start 後も CurrentFormat を null のままにする（形式が分からない場合の再現）</summary>
    public bool KeepFormatNull { get; set; }

    /// <summary>ほかのモードが開いている状態にする（Starts には数えない）</summary>
    public void OpenByOther(WaveFormat format)
    {
        IsRunning = true;
        CurrentFormat = format;
    }

    public void Stop()
    {
        StopCount++;
        IsRunning = false;
        CurrentFormat = null;
    }

    public void Raise(float[] samples) => DataAvailable?.Invoke(this, new AudioInputEventArgs(samples, samples.Length));

    public void RaiseStopped(Exception? error)
    {
        IsRunning = false;
        CurrentFormat = null;
        Stopped?.Invoke(this, error);
    }
}

/// <summary>テスト用の共通サービス一式。</summary>
public sealed class TestEnvironment
{
    public FakeSynthFactory Factory { get; } = new();

    public FakeAudioOutput Output { get; } = new();

    public FakeDialogs Dialogs { get; } = new();

    public FakeSettings Settings { get; } = new();

    public FakeStatus Status { get; } = new();

    /// <summary>時間のかかる処理の一覧（Issue #181）</summary>
    public MusicSoftware.Core.Services.BackgroundTaskList Tasks { get; } = new();

    public FakeLogger Logger { get; } = new();

    public FakeNavigator Navigator { get; } = new();

    public FakePlaylistSink Playlist { get; } = new();

    public FakeDispatcher Dispatcher { get; } = new();

    public FakeMidiInput Midi { get; } = new();

    public FakeAudioInput Input { get; } = new();

    /// <summary>空き容量（既定は「分からない」＝確かめない）</summary>
    public FakeFreeSpace FreeSpace { get; } = new();

    /// <summary>VST3 ホスト（既定は使えない扱い）</summary>
    public MusicSoftware.Audio.Plugins.IVst3Host Vst3Host { get; set; } = MusicSoftware.Audio.Plugins.UnsupportedVst3Host.Instance;

    public ModeContext CreateContext() => new()
    {
        Dispatcher = Dispatcher,
        Dialogs = Dialogs,
        Settings = Settings,
        Logger = Logger,
        Status = Status,
        Tasks = Tasks,
        Navigator = Navigator,
        AudioOutput = Output,
        AudioInput = Input,
        MidiInput = Midi,
        SynthesizerFactory = Factory,
        PlaylistSink = Playlist,
        Vst3Host = Vst3Host,
        FreeSpace = FreeSpace,
    };
}

/// <summary>テストごとの一時フォルダ。</summary>
public sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "seqtest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, true);
        }
        catch (IOException)
        {
        }
    }
}
