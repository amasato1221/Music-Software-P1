using MusicSoftware.App.Avalonia;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Feedback;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;
using NAudio.Wave;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>出力デバイスの偽物。</summary>
public sealed class FakeOutput : IAudioOutputDevice
{
    /// <inheritdoc />
    public event EventHandler? DeviceChanged;

    /// <summary>Start で投げる例外</summary>
    public Exception? StartError { get; set; }

    /// <summary>GetDevices で投げる例外</summary>
    public Exception? ListError { get; set; }

    /// <summary>Start に渡されたデバイス</summary>
    public List<string?> Started { get; } = new();

    /// <summary>閉じたか</summary>
    public bool Disposed { get; private set; }

    /// <summary>一覧</summary>
    public List<AudioDeviceInfo> Devices { get; } = new() { new AudioDeviceInfo("spk", "スピーカー", true), new AudioDeviceInfo("hp", "ヘッドホン", false) };

    /// <inheritdoc />
    public WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    /// <inheritdoc />
    public float MasterVolume { get; set; } = 1;

    /// <inheritdoc />
    public string DeviceName { get; set; } = "スピーカー";

    /// <inheritdoc />
    public TimeSpan Latency => TimeSpan.FromMilliseconds(10);

    /// <summary>音声処理の負荷（null は測らない出力）</summary>
    public MusicSoftware.Audio.Mixing.AudioLoadMeter? Load { get; set; }

    /// <inheritdoc />
    public IDisposable AddSource(ISampleProvider source, string name) => new Nothing();

    /// <inheritdoc />
    public IReadOnlyList<AudioDeviceInfo> GetDevices() => ListError is null ? Devices : throw ListError;

    /// <inheritdoc />
    public void Start(string? deviceId, int bufferMs)
    {
        Started.Add(deviceId);
        if (StartError is not null)
        {
            throw StartError;
        }
    }

    /// <summary>デバイスが変わったことにする。</summary>
    public void RaiseChanged(string name)
    {
        DeviceName = name;
        DeviceChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;

    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }
}

/// <summary>入力デバイスの偽物。</summary>
public sealed class FakeInput : IAudioInputDevice
{
    /// <inheritdoc />
    public event EventHandler<AudioInputEventArgs>? DataAvailable { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler<Exception?>? Stopped { add { } remove { } }

    /// <summary>閉じたか</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public bool IsRunning => false;

    /// <inheritdoc />
    public WaveFormat? CurrentFormat => null;

    /// <inheritdoc />
    public IReadOnlyList<AudioDeviceInfo> GetDevices() => Array.Empty<AudioDeviceInfo>();

    /// <inheritdoc />
    public void Start(string? deviceId, WaveFormat requestedFormat)
    {
    }

    /// <inheritdoc />
    public void Stop()
    {
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}

/// <summary>MIDI 入力の偽物。</summary>
public sealed class FakeMidi : IMidiInputDevice
{
    /// <inheritdoc />
    public event EventHandler<MidiMessage>? MessageReceived { add { } remove { } }

    /// <summary>GetDevices で投げる例外</summary>
    public Exception? ListError { get; set; }

    /// <summary>開いたデバイス</summary>
    public List<string?> Opened { get; } = new();

    /// <summary>閉じたか</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public string? CurrentDevice => Opened.LastOrDefault();

    /// <inheritdoc />
    public IReadOnlyList<string> GetDevices() => ListError is null ? new[] { "キーボード" } : throw ListError;

    /// <inheritdoc />
    public void Open(string? deviceName) => Opened.Add(deviceName);

    /// <inheritdoc />
    public void Close()
    {
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}

/// <summary>WAV への変換の偽物（使わない）。</summary>
public sealed class FakeConverter : IAudioFileConverter
{
    /// <inheritdoc />
    public void ConvertToWav(string source, string destination) => File.Copy(source, destination, true);
}

/// <summary>メモリに置く設定。</summary>
public sealed class MemorySettings : ISettingsStore
{
    private readonly Dictionary<string, object> _values = new();

    /// <summary>Load で投げる例外（null は投げない）</summary>
    public Func<string, Exception?> LoadError { get; set; } = _ => null;

    /// <summary>Save で投げる例外（null は投げない）</summary>
    public Func<string, Exception?> SaveError { get; set; } = _ => null;

    /// <summary>Flush した回数</summary>
    public int Flushed { get; private set; }

    /// <inheritdoc />
    public T Load<T>(string section)
        where T : class, new()
    {
        if (LoadError(section) is { } error)
        {
            throw error;
        }

        return _values.TryGetValue(section, out object? value) ? (T)value : new T();
    }

    /// <inheritdoc />
    public void Save<T>(string section, T value)
        where T : class
    {
        if (SaveError(section) is { } error)
        {
            throw error;
        }

        _values[section] = value;
    }

    /// <inheritdoc />
    public void Flush() => Flushed++;

    /// <summary>保存されているか</summary>
    public bool Has(string section) => _values.ContainsKey(section);
}

/// <summary>更新の確認の偽物（インストールされていない）。</summary>
public sealed class FakeUpdateClient : IUpdateClient
{
    /// <summary>インストールされているか</summary>
    public bool Installed { get; set; }

    /// <summary>見つかる更新（null はなし）</summary>
    public UpdateCheckResult? Available { get; set; }

    /// <inheritdoc />
    public bool IsInstalled => Installed;

    /// <inheritdoc />
    public string? CurrentVersion => Installed ? "1.2.3" : null;

    /// <inheritdoc />
    public Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken) => Task.FromResult(Available);

    /// <inheritdoc />
    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public void ApplyAndRestart()
    {
    }

    /// <inheritdoc />
    public void ApplyOnExit(bool restart)
    {
    }
}

/// <summary>ダイアログの偽物（何もしない）。</summary>
public sealed class FakeDialogs : IDialogService
{
    /// <inheritdoc />
    public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => Array.Empty<string>();

    /// <inheritdoc />
    public string? SaveFile(string title, string filter, string defaultFileName) => null;

    /// <inheritdoc />
    public string? PickFolder(string title) => null;

    /// <inheritdoc />
    public bool Confirm(string title, string message) => false;

    /// <inheritdoc />
    public void ShowError(string title, string message)
    {
    }
}

/// <summary>画面のスレッドの偽物（すぐ実行する）。</summary>
public sealed class ImmediateDispatcher : IUiDispatcher
{
    /// <inheritdoc />
    public void Post(Action action) => action();

    /// <inheritdoc />
    public bool CheckAccess() => true;
}

/// <summary>ログを覚える。</summary>
public sealed class ListLogger : IAppLogger
{
    /// <summary>書いた行</summary>
    public List<string> Lines { get; } = new();

    /// <inheritdoc />
    public void Info(string message) => Lines.Add("I " + message);

    /// <inheritdoc />
    public void Warn(string message, Exception? exception = null) => Lines.Add("W " + message);

    /// <inheritdoc />
    public void Error(string message, Exception? exception = null) => Lines.Add("E " + message);
}

/// <summary>意見の送り先の偽物。</summary>
public sealed class FakeFeedback : IFeedbackSender
{
    /// <summary>送った意見</summary>
    public List<FeedbackRequest> Sent { get; } = new();

    /// <inheritdoc />
    public Task<bool> SendAsync(FeedbackRequest request)
    {
        Sent.Add(request);
        return Task.FromResult(true);
    }
}

/// <summary>テスト用の部品一式。</summary>
internal sealed class TestRig
{
    /// <summary>出力</summary>
    public FakeOutput Output { get; } = new();

    /// <summary>入力</summary>
    public FakeInput Input { get; } = new();

    /// <summary>MIDI</summary>
    public FakeMidi Midi { get; } = new();

    /// <summary>設定</summary>
    public MemorySettings Settings { get; } = new();

    /// <summary>更新の確認</summary>
    public FakeUpdateClient Update { get; } = new();

    /// <summary>ログ</summary>
    public ListLogger Logger { get; } = new();

    /// <summary>OS ごとの部品</summary>
    public PlatformServices Platform => new()
    {
        AudioOutput = Output,
        AudioInput = Input,
        MidiInput = Midi,
        AudioFiles = new BasicAudioFileReaders(),
        Mp3Encoder = UnsupportedMp3FileEncoder.Instance,
        DesktopShell = UnsupportedDesktopShell.Instance,
        WavConverter = new FakeConverter(),
        AppIcon = AppIcon,
    };

    /// <summary>Dock のアイコン（Issue #181）</summary>
    public FakeAppIcon AppIcon { get; } = new();

    /// <summary>組み立ての材料（モードは「準備中」のもの）。</summary>
    public AppHostOptions Options(IUiDispatcher? dispatcher = null, Func<ModeContext, IAppLogger, IReadOnlyList<MusicSoftware.Shared.Avalonia.Modes.IModeViewFactory>>? modes = null, IFeedbackSender? feedback = null) => new()
    {
        Logger = Logger,
        Settings = Settings,
        Platform = Platform,
        Dispatcher = dispatcher ?? new ImmediateDispatcher(),
        Dialogs = new FakeDialogs(),
        Problems = NullProblemReporter.Instance,
        CreateUpdateClient = _ => Update,
        AppVersion = "1.2.3",
        Changelog = "# 更新履歴\n\n## 1.2.3\n\n- テスト\n",
        UserGuide = new[] { "# はじめに\n全体の説明", "# プレイヤー\n<!-- mode: player -->\nプレイヤーの説明", "# シーケンサー\n<!-- mode: sequencer -->\nシーケンサーの説明" },
        SoundFontPath = Path.Combine(Path.GetTempPath(), "存在しない.sf2"),
        CreateModes = modes ?? ModeCatalog.CreateAll,
        Feedback = feedback,
        ReadLog = () => "ログ",
    };
}

/// <summary>Dock のアイコンの偽物（出したまとめと、知らせた回数を残す）。</summary>
internal sealed class FakeAppIcon : MusicSoftware.Core.Services.IAppIconProgress
{
    public List<MusicSoftware.Core.Services.TaskProgressSummary> Shown { get; } = new();

    public int Attention { get; private set; }

    public void Show(MusicSoftware.Core.Services.TaskProgressSummary summary) => Shown.Add(summary);

    public void RequestAttention() => Attention++;
}
