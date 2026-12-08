using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Preview;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using NAudio.Wave;

namespace MusicSoftware.Browser.Tests.Fakes;

/// <summary>テスト用の偽物の共通サービス一式。</summary>
internal sealed class FakeServices
{
    public FakeDialogs Dialogs { get; } = new();
    public FakeSettings Settings { get; } = new();
    public FakeLogger Logger { get; } = new();
    public FakeStatus Status { get; } = new();
    public FakeNavigator Navigator { get; } = new();
    public FakeAudioOutput AudioOutput { get; } = new();
    public FakeSynthFactory Instruments { get; } = new();
    public FakePlaylistSink Playlist { get; } = new();

    public ModeContext CreateContext() => new()
    {
        Dispatcher = new ImmediateDispatcher(),
        Dialogs = Dialogs,
        Settings = Settings,
        Logger = Logger,
        Status = Status,
        Navigator = Navigator,
        AudioOutput = AudioOutput,
        AudioInput = new NullAudioInput(),
        MidiInput = new NullMidiInput(),
        SynthesizerFactory = Instruments,
        PlaylistSink = Playlist,
    };
}

internal sealed class ImmediateDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();

    public bool CheckAccess() => true;
}

internal sealed class FakeDialogs : IDialogService
{
    public Queue<bool> ConfirmAnswers { get; } = new();
    public List<string> Errors { get; } = new();
    public string? FolderResult { get; set; }

    public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => Array.Empty<string>();

    public string? SaveFile(string title, string filter, string defaultFileName) => null;

    public string? PickFolder(string title) => FolderResult;

    public bool Confirm(string title, string message) => ConfirmAnswers.Count == 0 || ConfirmAnswers.Dequeue();

    public void ShowError(string title, string message) => Errors.Add(message);
}

internal sealed class FakeSettings : ISettingsStore
{
    public Dictionary<string, object> Values { get; } = new();

    public T Load<T>(string section) where T : class, new() =>
        Values.TryGetValue(section, out object? value) && value is T typed ? typed : new T();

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
    public List<string> Switched { get; } = new();

    public string CurrentModeId => Switched.Count == 0 ? "browser" : Switched[^1];

    public void SwitchTo(string modeId) => Switched.Add(modeId);
}

internal sealed class FakePlaylistSink : IPlaylistSink
{
    public List<(string[] Files, bool PlayNow)> Calls { get; } = new();

    public void Enqueue(IEnumerable<string> filePaths, bool playNow) => Calls.Add((filePaths.ToArray(), playNow));
}

internal sealed class FakeAudioOutput : IAudioOutput
{
    /// <summary>出力先を開いているか（false で「スピーカー未選択」を再現する）</summary>
    public bool IsDeviceOpen { get; set; } = true;

    public bool Fail { get; set; }
    public List<ISampleProvider> Sources { get; } = new();
    public int Removed { get; private set; }

    public event EventHandler? DeviceChanged
    {
        add { }
        remove { }
    }

    public WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    public float MasterVolume { get; set; } = 1;

    public string DeviceName => "テスト";

    public TimeSpan Latency => TimeSpan.Zero;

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

/// <summary>呼ばれた操作と、そのときの位置（フレーム）を記録する楽器。</summary>
internal sealed class FakeSynth : ISynthesizer
{
    private long _frames;

    public FakeSynth(string preset, int channels = 2, int rate = 1000)
    {
        PresetName = preset;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);
    }

    public List<string> Events { get; } = new();

    /// <summary>1回の Read で返すサンプル数の上限（null なら要求どおり）</summary>
    public int? ReadLimit { get; set; }

    public bool Disposed { get; private set; }

    public WaveFormat WaveFormat { get; }

    public IReadOnlyList<string> PresetNames => new[] { PresetName };

    public string PresetName { get; private set; }

    public int Read(Span<float> buffer)
    {
        int count = ReadLimit is int limit ? Math.Min(limit, buffer.Length) : buffer.Length;
        buffer[..count].Fill(0.1f);
        _frames += count / WaveFormat.Channels;
        return count;
    }

    public void NoteOn(int note, float velocity) => Events.Add($"on{note}@{_frames}");

    public void NoteOff(int note) => Events.Add($"off{note}@{_frames}");

    public void AllNotesOff() => Events.Add($"alloff@{_frames}");

    public void SetPitchBend(float semitones)
    {
    }

    public void SetControl(int controller, float value)
    {
    }

    public void LoadPreset(string presetName) => PresetName = presetName;

    public void Dispose() => Disposed = true;
}

internal sealed class FakeSynthFactory : ISynthesizerFactory
{
    public List<FakeSynth> Created { get; } = new();

    public ISynthesizer Create(string? presetName = null)
    {
        var synth = new FakeSynth(presetName ?? "");
        Created.Add(synth);
        return synth;
    }
}

internal sealed class FakeOpener : IAudioFileOpener
{
    public Exception? Error { get; set; }
    public List<FakeOwner> Owners { get; } = new();

    public OpenedAudio Open(string path)
    {
        if (Error is not null)
        {
            throw Error;
        }

        var owner = new FakeOwner();
        Owners.Add(owner);
        return new OpenedAudio(new FakeSynth("file"), owner);
    }
}

internal sealed class FakeOwner : IDisposable
{
    public bool Disposed { get; private set; }

    public void Dispose() => Disposed = true;
}

internal sealed class FakeInfoReader : IAudioInfoReader
{
    public Dictionary<string, TimeSpan?> Durations { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Calls { get; } = new();

    public TimeSpan? GetDuration(string path)
    {
        Calls.Add(path);
        return Durations.TryGetValue(Path.GetFileName(path), out TimeSpan? d) ? d : null;
    }
}

/// <summary>読み込み先と素材の知らせ元を兼ねる偽物のモード。</summary>
internal sealed class FakeTarget : IAssetLoadTarget, IAssetProvider
{
    public FakeTarget(string modeId, Func<AssetKind, string?> label)
    {
        ModeId = modeId;
        Label = label;
    }

    public string ModeId { get; }
    public Func<AssetKind, string?> Label { get; }
    public bool Result { get; set; } = true;
    public List<AssetReference> Loaded { get; } = new();
    public List<AssetReference> Assets { get; } = new();
    public Exception? ListError { get; set; }

    public string AssetSourceName => "偽" + ModeId;

    public string? GetLoadLabel(AssetKind kind) => Label(kind);

    public bool LoadAsset(AssetReference asset)
    {
        Loaded.Add(asset);
        return Result;
    }

    public IReadOnlyList<AssetReference> ListAssets() => ListError is null ? Assets : throw ListError;
}

internal sealed class NullAudioInput : IAudioInput
{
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

    public bool IsRunning => false;

    public WaveFormat? CurrentFormat => null;

    public IReadOnlyList<AudioDeviceInfo> GetDevices() => Array.Empty<AudioDeviceInfo>();

    public void Start(string? deviceId, WaveFormat requestedFormat)
    {
    }

    public void Stop()
    {
    }
}

internal sealed class NullMidiInput : IMidiInput
{
    public event EventHandler<MidiMessage>? MessageReceived
    {
        add { }
        remove { }
    }

    public string? CurrentDevice => null;

    public IReadOnlyList<string> GetDevices() => Array.Empty<string>();

    public void Open(string? deviceName)
    {
    }

    public void Close()
    {
    }
}

/// <summary>テスト用の一時フォルダ（終わったら消す）。</summary>
internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "browser-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string relative, int bytes = 4)
    {
        string full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllBytes(full, new byte[bytes]);
        return full;
    }

    /// <summary>無音の WAV を作る。</summary>
    public string Wav(string relative, double seconds, int rate = 8000)
    {
        string full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        using var writer = new WaveFileWriter(full, new WaveFormat(rate, 16, 1));
        writer.Write(new byte[(int)(seconds * rate) * 2], 0, (int)(seconds * rate) * 2);
        return full;
    }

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
