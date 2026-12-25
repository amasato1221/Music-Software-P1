using System.Text.Json;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Recorder.Platform;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Tests;

/// <summary>テスト用の一時フォルダ（Dispose で消す）。</summary>
public sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rec-test-" + Guid.NewGuid().ToString("N"));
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 消せなくてもテストの結果には関係ない
        }
    }
}

/// <summary>テスト用の音の作り方。</summary>
public static class TestAudio
{
    /// <summary>サイン波（インターリーブ、全チャンネル同じ）</summary>
    public static float[] Sine(double frequency, int sampleRate, int frames, int channels = 1, float amplitude = 0.5f)
    {
        var result = new float[frames * channels];
        for (int f = 0; f < frames; f++)
        {
            float v = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * f / sampleRate));
            for (int ch = 0; ch < channels; ch++)
            {
                result[f * channels + ch] = v;
            }
        }

        return result;
    }

    /// <summary>WAV ファイルを書く（float を 16bit PCM で）。</summary>
    public static void WriteWav(string path, float[] samples, int sampleRate, int channels, int bits = 16)
    {
        using var writer = new WaveFileWriter(path, new WaveFormat(sampleRate, bits, channels));
        writer.WriteSamples(samples, 0, samples.Length);
    }

    /// <summary>WAV ファイルを float で読む。</summary>
    public static (float[] Samples, WaveFormat Format) ReadWav(string path)
    {
        using var reader = new WaveFileReader(path);
        ISampleProvider provider = reader.ToSampleProvider();
        var list = new List<float>();
        var buffer = new float[4096];
        int read;
        while ((read = provider.Read(buffer)) > 0)
        {
            list.AddRange(buffer.Take(read));
        }

        return (list.ToArray(), reader.WaveFormat);
    }
}

/// <summary>配列を読み出す ISampleProvider。</summary>
public sealed class ArraySampleProvider(float[] samples, int sampleRate, int channels) : ISampleProvider
{
    private int _pos;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);

    public int Read(Span<float> buffer)
    {
        int n = Math.Min(buffer.Length, samples.Length - _pos);
        samples.AsSpan(_pos, n).CopyTo(buffer);
        _pos += n;
        return n;
    }
}

/// <summary>失敗を仕込める IRecorderFileSystem（ふだんは本物のファイルを使う）。</summary>
public sealed class FakeFileSystem : IRecorderFileSystem
{
    private readonly PhysicalRecorderFileSystem _real = PhysicalRecorderFileSystem.Instance;

    public Exception? CreateError { get; set; }
    public Exception? MoveError { get; set; }
    public Exception? CopyError { get; set; }
    public Exception? DeleteError { get; set; }
    public Exception? EnumerateError { get; set; }
    public Exception? WriteError { get; set; }
    public Exception? ReadError { get; set; }
    public Func<Stream, Stream>? WrapStream { get; set; }
    public List<string> Deleted { get; } = new();

    public bool FileExists(string path) => _real.FileExists(path);

    public bool DirectoryExists(string path) => _real.DirectoryExists(path);

    public void CreateDirectory(string path) => _real.CreateDirectory(path);

    public IEnumerable<string> EnumerateFiles(string directory, string pattern) =>
        EnumerateError is null ? _real.EnumerateFiles(directory, pattern) : throw EnumerateError;

    public void Move(string source, string destination)
    {
        if (MoveError is not null)
        {
            throw MoveError;
        }

        _real.Move(source, destination);
    }

    public void Copy(string source, string destination)
    {
        if (CopyError is not null)
        {
            throw CopyError;
        }

        _real.Copy(source, destination);
    }

    public void Delete(string path)
    {
        Deleted.Add(path);
        if (DeleteError is not null)
        {
            throw DeleteError;
        }

        _real.Delete(path);
    }

    public Stream Create(string path)
    {
        if (CreateError is not null)
        {
            throw CreateError;
        }

        Stream s = _real.Create(path);
        return WrapStream is null ? s : WrapStream(s);
    }

    public string ReadAllText(string path) => ReadError is null ? _real.ReadAllText(path) : throw ReadError;

    public void WriteAllText(string path, string content)
    {
        if (WriteError is not null)
        {
            throw WriteError;
        }

        _real.WriteAllText(path, content);
    }

    public long GetLength(string path) => _real.GetLength(path);

    public DateTime GetLastWriteTime(string path) => _real.GetLastWriteTime(path);
}

/// <summary>指定したバイト数を超えて書くと例外を出すストリーム（ディスクがいっぱいの再現）。</summary>
public sealed class LimitedStream(Stream inner, long limit, Exception error) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => inner.Position = value; }
    public override void Flush() => inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void SetLength(long value) => inner.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count)
    {
        if (inner.Position + count > limit)
        {
            throw error;
        }

        inner.Write(buffer, offset, count);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

public sealed class FakeRecycleBin : IRecycleBin
{
    public List<string> Moved { get; } = new();
    public Exception? Error { get; set; }

    public void MoveToRecycleBin(string path)
    {
        if (Error is not null)
        {
            throw Error;
        }

        Moved.Add(path);
        File.Delete(path);
    }
}

public sealed class FakeMp3Encoder : IMp3Encoder
{
    public bool IsAvailable { get; set; } = true;
    public Exception? Error { get; set; }
    public List<(string Wav, string Mp3, int Bitrate)> Calls { get; } = new();

    public void Encode(string wavPath, string mp3Path, int bitrateKbps)
    {
        Calls.Add((wavPath, mp3Path, bitrateKbps));
        if (Error is not null)
        {
            throw Error;
        }

        File.WriteAllText(mp3Path, "mp3");
    }
}

public sealed class ImmediateDispatcher : IUiDispatcher
{
    public bool Hold { get; set; }
    public List<Action> Pending { get; } = new();

    public void Post(Action action)
    {
        if (Hold)
        {
            Pending.Add(action);
        }
        else
        {
            action();
        }
    }

    public bool CheckAccess() => true;

    public void RunPending()
    {
        foreach (Action a in Pending.ToList())
        {
            Pending.Remove(a);
            a();
        }
    }
}

/// <summary>空き容量を決めておける調べ方（既定は「分からない」＝確かめない）。</summary>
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
    public Queue<bool> ConfirmAnswers { get; } = new();
    public List<string> Confirms { get; } = new();
    public List<(string Title, string Message)> Errors { get; } = new();
    public IReadOnlyList<string> OpenResult { get; set; } = Array.Empty<string>();
    public string? SaveResult { get; set; }
    public string? FolderResult { get; set; }

    public Exception? OpenError { get; set; }

    public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => OpenError is null ? OpenResult : throw OpenError;

    public string? SaveFile(string title, string filter, string defaultFileName) => SaveResult;

    public string? PickFolder(string title) => FolderResult;

    public bool Confirm(string title, string message)
    {
        Confirms.Add(message);
        return ConfirmAnswers.Count > 0 && ConfirmAnswers.Dequeue();
    }

    public void ShowError(string title, string message) => Errors.Add((title, message));
}

/// <summary>JSON で往復させる設定ストア（本物と同じく、保存した値を別のオブジェクトで返す）。</summary>
public sealed class FakeSettings : ISettingsStore
{
    public Dictionary<string, string> Sections { get; } = new();

    public T Load<T>(string section) where T : class, new() =>
        Sections.TryGetValue(section, out string? json) ? JsonSerializer.Deserialize<T>(json)! : new T();

    public void Save<T>(string section, T value) where T : class => Sections[section] = JsonSerializer.Serialize(value);

    public void Flush()
    {
    }
}

public sealed class FakeLogger : IAppLogger
{
    public List<string> Messages { get; } = new();

    public void Info(string message) => Messages.Add("INFO " + message);

    public void Warn(string message, Exception? ex = null) => Messages.Add("WARN " + message);

    public void Error(string message, Exception? ex = null) => Messages.Add("ERROR " + message);
}

public sealed class FakeStatus : IStatusReporter
{
    public List<string> Messages { get; } = new();

    public void Report(string message) => Messages.Add(message);
}

public sealed class FakeNavigator : IModeNavigator
{
    public string CurrentModeId { get; private set; } = "recorder";

    public void SwitchTo(string modeId) => CurrentModeId = modeId;
}

public sealed class FakeSink : IPlaylistSink
{
    public List<(string[] Files, bool PlayNow)> Calls { get; } = new();

    public void Enqueue(IEnumerable<string> filePaths, bool playNow) => Calls.Add((filePaths.ToArray(), playNow));
}

/// <summary>「送る ▾」の送り先（音声を受け取ったら記録する。プレイヤーの送り先はプレイリストへ渡す）。</summary>
public sealed class FakeSendTarget : IAssetLoadTarget
{
    private readonly FakeSink? _sink;

    public FakeSendTarget(string modeId, string label, FakeSink? sink = null)
    {
        ModeId = modeId;
        Label = label;
        _sink = sink;
    }

    public string ModeId { get; }

    public string Label { get; }

    public List<AssetReference> Loaded { get; } = new();

    public string? GetLoadLabel(AssetKind kind) => AssetKinds.IsAudio(kind) ? Label : null;

    public bool LoadAsset(AssetReference asset)
    {
        Loaded.Add(asset);
        _sink?.Enqueue(new[] { asset.FilePath! }, playNow: true);
        return true;
    }
}

public sealed class FakeAudioOutput : IAudioOutput
{
    /// <summary>出力先を開いているか（false で「スピーカー未選択」を再現する）</summary>
    public bool IsDeviceOpen { get; set; } = true;

    public event EventHandler? DeviceChanged
    {
        add { }
        remove { }
    }

    public Dictionary<string, ISampleProvider> Sources { get; } = new();

    public Exception? AddError { get; set; }

    public WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    public float MasterVolume { get; set; } = 1;

    public string DeviceName => "テスト出力";

    public TimeSpan Latency => TimeSpan.FromMilliseconds(10);

    public IDisposable AddSource(ISampleProvider source, string name)
    {
        if (AddError is not null)
        {
            throw AddError;
        }

        Sources[name] = source;
        return new Handle(() => Sources.Remove(name));
    }

    private sealed class Handle(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}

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

    /// <summary>Start 後も CurrentFormat を null のままにする（形式が分からない場合の再現）</summary>
    public bool KeepFormatNull { get; set; }

    public bool IsRunning { get; private set; }

    public WaveFormat? CurrentFormat { get; set; }

    /// <summary>入力の遅れ（既定 0）</summary>
    public TimeSpan Latency { get; set; }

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

/// <summary>ModeContext と RecorderPlatform のまとめ。</summary>
public sealed class TestEnvironment : IDisposable
{
    public TestEnvironment()
    {
        Context = new ModeContext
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
            MidiInput = null!,
            SynthesizerFactory = null!,
            PlaylistSink = Sink,
            FreeSpace = FreeSpace,
        };

        // 「送る ▾」の送り先：プレイヤー・サンプラーと、自分（録音・エフェクト。メニューから除かれる）
        var router = new AssetLoadRouter(Navigator);
        router.Register(new FakeSendTarget(ModeIds.Player, "プレイヤーで再生", Sink));
        router.Register(SamplerTarget);
        router.Register(new FakeSendTarget(ModeIds.Recorder, "録音・エフェクトへ"));
        Context.AudioSend.Router = router;
    }

    public FakeSendTarget SamplerTarget { get; } = new("sampler", "サンプラーのパッドへ");

    public TempDir Temp { get; } = new();
    public ImmediateDispatcher Dispatcher { get; } = new();
    public FakeDialogs Dialogs { get; } = new();
    public FakeSettings Settings { get; } = new();
    public FakeLogger Logger { get; } = new();
    public FakeStatus Status { get; } = new();
    /// <summary>時間のかかる処理の一覧（Issue #181）</summary>
    public MusicSoftware.Core.Services.BackgroundTaskList Tasks { get; } = new();
    public FakeNavigator Navigator { get; } = new();
    public FakeAudioOutput Output { get; } = new();
    public FakeAudioInput Input { get; } = new();
    public FakeSink Sink { get; } = new();
    public FakeFreeSpace FreeSpace { get; } = new();
    public FakeFileSystem Files { get; } = new();
    public FakeRecycleBin RecycleBin { get; } = new();
    public FakeMp3Encoder Mp3 { get; } = new();
    public DateTime Now { get; set; } = new(2026, 12, 7, 10, 15, 0);
    public IVst3Host Vst3Host { get; set; } = UnsupportedVst3Host.Instance;
    public ModeContext Context { get; }

    public string RecordingFolder => Temp.File("録音");

    public string PresetFolder => Temp.File("presets");

    public RecorderPlatform Platform => new()
    {
        FileSystem = Files,
        RecycleBin = RecycleBin,
        FileOpener = new WaveFileOpener(),
        Mp3Encoder = Mp3,
        Clock = () => Now,
        DefaultRecordingFolder = RecordingFolder,
        PresetFolder = PresetFolder,
        TunerScheduler = a => a(),
        Vst3Host = Vst3Host,
    };

    public void Dispose() => Temp.Dispose();
}
