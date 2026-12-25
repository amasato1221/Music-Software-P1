using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Player.Chords;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Services;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests.Fakes;

/// <summary>時刻を自由に進められる TimeProvider。</summary>
public sealed class FakeTimeProvider : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;

    /// <summary>日付の表示に使う時間帯（既定は UTC。テストの結果が PC の時間帯で変わらないように）</summary>
    public TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Utc;

    public override TimeZoneInfo LocalTimeZone => Zone;

    public void Advance(TimeSpan span) => Now += span;
}

/// <summary>ディスパッチャー。Immediate=true ならその場で実行、false なら Pending にためる。</summary>
public sealed class FakeDispatcher : IUiDispatcher
{
    public bool Immediate { get; set; } = true;
    public bool OnUiThread { get; set; } = true;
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

    public bool CheckAccess() => OnUiThread;

    public void RunPending()
    {
        var actions = Pending.ToList();
        Pending.Clear();
        actions.ForEach(a => a());
    }
}

public sealed class RecordingLogger : IAppLogger
{
    public List<string> Messages { get; } = new();
    public void Info(string message) => Messages.Add("INFO " + message);
    public void Warn(string message, Exception? ex = null) => Messages.Add("WARN " + message);
    public void Error(string message, Exception? ex = null) => Messages.Add("ERROR " + message);
}

public sealed class RecordingStatus : IStatusReporter
{
    public List<string> Messages { get; } = new();

    /// <summary>種類つきで届いたお知らせ（文は <see cref="Messages"/> にも入る）</summary>
    public List<StatusNotice> Notices { get; } = new();

    public void Report(string message) => Messages.Add(message);

    public void Report(StatusNotice notice)
    {
        Notices.Add(notice);
        Messages.Add(notice.Message);
    }

    /// <summary>文が一致するお知らせ</summary>
    public StatusNotice Notice(string message) => Notices.Single(n => n.Message == message);
}

public sealed class MemorySettingsStore : ISettingsStore
{
    public Dictionary<string, object> Sections { get; } = new();
    public T Load<T>(string section) where T : class, new() =>
        Sections.TryGetValue(section, out object? value) && value is T t ? t : new T();
    public void Save<T>(string section, T value) where T : class => Sections[section] = value;
    public void Flush() { }
}

/// <summary>ダイアログの戻り値を決めておける偽物。</summary>
public sealed class FakeDialogs : IDialogService
{
    public Queue<IReadOnlyList<string>> OpenResults { get; } = new();
    public string? SaveResult { get; set; }
    public string? FolderResult { get; set; }
    public bool ConfirmResult { get; set; } = true;
    public List<string> Errors { get; } = new();
    public int ConfirmCount { get; private set; }
    public List<string> ConfirmMessages { get; } = new();
    public List<string> OpenFilters { get; } = new();

    public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect)
    {
        OpenFilters.Add(filter);
        return OpenResults.Count > 0 ? OpenResults.Dequeue() : Array.Empty<string>();
    }

    public string? SaveFile(string title, string filter, string defaultFileName) => SaveResult;
    public string? PickFolder(string title) => FolderResult;

    public bool Confirm(string title, string message)
    {
        ConfirmCount++;
        ConfirmMessages.Add(message);
        return ConfirmResult;
    }

    public void ShowError(string title, string message) => Errors.Add(message);
}

/// <summary>メモリ上のテキストファイル。Throw を設定すると読み書きで例外。</summary>
public sealed class FakeTextFileStore : ITextFileStore
{
    public Dictionary<string, string> Files { get; } = new();
    public Exception? Throw { get; set; }

    public string ReadAllText(string path)
    {
        if (Throw is not null) throw Throw;
        return Files.TryGetValue(path, out string? text) ? text : throw new FileNotFoundException(path);
    }

    public void WriteAllText(string path, string content)
    {
        if (Throw is not null) throw Throw;
        Files[path] = content;
    }

    public bool Exists(string path) => Files.ContainsKey(path);
}

/// <summary>共通ミキサーの偽物（追加された音を記録する）。</summary>
public sealed class FakeAudioOutput : IAudioOutput
{
    /// <summary>出力先を開いているか（false で「スピーカー未選択」を再現する）</summary>
    public bool IsDeviceOpen { get; set; } = true;

    public List<(ISampleProvider Source, string Name, Registration Handle)> Sources { get; } = new();

#pragma warning disable CS0067 // 使わないイベント
    public event EventHandler? DeviceChanged;
#pragma warning restore CS0067

    public WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
    public float MasterVolume { get; set; } = 1f;
    public string DeviceName => "偽物";
    public TimeSpan Latency => TimeSpan.Zero;

    public bool ThrowOnAdd { get; set; }

    public IDisposable AddSource(ISampleProvider source, string name)
    {
        if (ThrowOnAdd) throw new ArgumentException("追加できません");
        var handle = new Registration();
        Sources.Add((source, name, handle));
        return handle;
    }

    public sealed class Registration : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }
}

/// <summary>決まった値を出し続けるデコーダー（長さはフレーム数で指定）。</summary>
public sealed class FakeDecoder : IAudioDecoder
{
    private long _frame;

    public FakeDecoder(int sampleRate = 48000, int channels = 2, long totalFrames = 48000, float value = 0.5f)
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
        TotalFrames = totalFrames;
        Value = value;
    }

    public WaveFormat WaveFormat { get; }
    public long TotalFrames { get; }
    public float Value { get; }
    public bool Disposed { get; private set; }

    public TimeSpan CurrentTime
    {
        get => TimeSpan.FromSeconds((double)_frame / WaveFormat.SampleRate);
        set => _frame = (long)(value.TotalSeconds * WaveFormat.SampleRate);
    }

    public TimeSpan TotalTime => TimeSpan.FromSeconds((double)TotalFrames / WaveFormat.SampleRate);

    public int Read(Span<float> buffer)
    {
        int channels = WaveFormat.Channels;
        long frames = Math.Min(buffer.Length / channels, TotalFrames - _frame);
        int count = (int)Math.Max(frames, 0) * channels;
        for (int i = 0; i < count; i++)
        {
            // チャンネルごとに値を変えて、どのチャンネルか分かるようにする
            buffer[i] = Value * ((i % channels) + 1);
        }

        _frame += count / channels;
        return count;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>再生エンジンの偽物。操作を記録する。</summary>
public sealed class FakeEngine : IPlaybackEngine
{
    public event EventHandler? PlaybackEnded;
    public event EventHandler<float[]>? SpectrumSamples;

    public List<string> Calls { get; } = new();
    public HashSet<string> FailingPaths { get; } = new();
    public string? LoadedPath { get; private set; }
    public bool IsLoaded => LoadedPath is not null;
    public bool IsPlaying { get; private set; }
    public bool HasEnded { get; set; }
    public TimeSpan Position { get; set; }
    public TimeSpan Duration { get; set; } = TimeSpan.FromSeconds(100);
    public int SampleRate { get; set; } = 48000;
    public float Volume { get; set; } = 1f;
    public bool EqualizerEnabled { get; set; } = true;
    public float[] Gains { get; } = new float[10];
    public int PitchSemitones { get; set; }
    public double Speed { get; set; } = 1.0;
    public bool Disposed { get; private set; }
    public bool HasEndedSubscribers => PlaybackEnded is not null;

    public void Load(string path)
    {
        Calls.Add("Load:" + path);
        if (FailingPaths.Contains(path))
        {
            LoadedPath = null;
            throw new InvalidOperationException("broken file");
        }

        LoadedPath = path;
        Position = TimeSpan.Zero;
        HasEnded = false;
    }

    public void Unload()
    {
        Calls.Add("Unload");
        LoadedPath = null;
        IsPlaying = false;
    }

    public void Play()
    {
        Calls.Add("Play");
        IsPlaying = true;
    }

    public void Pause()
    {
        Calls.Add("Pause");
        IsPlaying = false;
    }

    public void Stop()
    {
        Calls.Add("Stop");
        IsPlaying = false;
        Position = TimeSpan.Zero;
    }

    public void SetEqualizerGain(int band, float gainDb) => Gains[band] = gainDb;

    public void Dispose() => Disposed = true;

    /// <summary>曲の最後まで再生したことにする。</summary>
    public void RaiseEnded()
    {
        HasEnded = true;
        IsPlaying = false;
        PlaybackEnded?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseSamples(float[] samples) => SpectrumSamples?.Invoke(this, samples);
}

public sealed class FakeTagReader : ITagReader
{
    public Dictionary<string, TrackInfo> Infos { get; } = new();
    public HashSet<string> Failing { get; } = new();

    public TrackInfo Read(string path)
    {
        if (Failing.Contains(path)) throw new IOException("タグ読み取り失敗");
        return Infos.TryGetValue(path, out TrackInfo? info) ? info : TrackInfo.FromPath(path) with { Duration = TimeSpan.FromSeconds(60) };
    }
}

public sealed class FakeWaveformLoader : IWaveformLoader
{
    public Exception? Throw { get; set; }
    public float[] Result { get; set; } = [0.1f, 0.5f, 1f];
    public Action? BeforeReturn { get; set; }

    public float[] Load(string path, int points, CancellationToken cancellationToken)
    {
        if (Throw is not null) throw Throw;
        BeforeReturn?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        return Result;
    }
}

/// <summary>コード解析の偽物。</summary>
public sealed class FakeChordAnalyzer : IChordAnalyzer
{
    public ChordTimeline Result { get; set; } = ChordTimeline.Empty;
    public Exception? Throw { get; set; }
    public List<string> Paths { get; } = new();

    public ChordTimeline Analyze(string path, CancellationToken cancellationToken)
    {
        Paths.Add(path);
        if (Throw is not null) throw Throw;
        return Result;
    }
}

/// <summary>ViewModel のテスト用の部品一式。</summary>
public sealed class PlayerFixture
{
    public FakeDispatcher Dispatcher { get; } = new();
    public FakeDialogs Dialogs { get; } = new();
    public MemorySettingsStore Settings { get; } = new();
    public RecordingLogger Logger { get; } = new();
    public RecordingStatus Status { get; } = new();
    /// <summary>時間のかかる処理の一覧（Issue #181）</summary>
    public MusicSoftware.Core.Services.BackgroundTaskList Tasks { get; } = new();
    public FakeEngine Engine { get; } = new();
    public FakeAudioOutput Output { get; } = new();
    public FakeTagReader Tags { get; } = new();
    public FakeWaveformLoader Waveform { get; } = new();
    public FakeChordAnalyzer Chords { get; } = new();
    public FakeTextFileStore Files { get; } = new();
    public FakeTimeProvider Time { get; } = new();
    public HashSet<string> ExistingFiles { get; } = new();
    public bool AllFilesExist { get; set; } = true;
    public Dictionary<string, string[]> Folders { get; } = new();
    public Exception? FolderError { get; set; }

    /// <summary>曲ごとの記録の保存先（null なら設定の "player.songs" 区画）</summary>
    public ISettingsStore? SongStore { get; set; }

    public ModeContext Context => new()
    {
        Dispatcher = Dispatcher,
        Dialogs = Dialogs,
        Settings = Settings,
        Logger = Logger,
        Status = Status,
        Tasks = Tasks,
        Navigator = null!,
        AudioOutput = Output,
        AudioInput = null!,
        MidiInput = null!,
        SynthesizerFactory = null!,
        PlaylistSink = null!,
        ProblemReporter = Problems,
        AudioSend = AudioSend,
        MediaSession = Media,
        FreeSpace = FreeSpace,
    };

    /// <summary>OS のメディア操作の窓口（偽物）</summary>
    public FakeMediaSession Media { get; } = new();

    public RecordingProblemReporter Problems { get; } = new();

    /// <summary>空き容量（既定は「分からない」＝確かめない）</summary>
    public FakeFreeSpace FreeSpace { get; } = new();

    /// <summary>「送る ▾」の窓口（テストで送り先をつなぐ）</summary>
    public MusicSoftware.Core.Assets.AudioSendService AudioSend { get; } = new();

    public PlayerDependencies Deps => new()
    {
        Engine = Engine,
        TagReader = Tags,
        WaveformLoader = Waveform,
        ChordAnalyzer = Chords,
        FileStore = Files,
        SongStore = SongStore,
        Time = Time,
        Random = new Random(1234),
        FileExists = p => AllFilesExist || ExistingFiles.Contains(p),
        EnumerateFolder = f => FolderError is not null ? throw FolderError : Folders[f],
        RunInBackground = action =>
        {
            action();
            return Task.CompletedTask;
        },
    };

    public PlayerViewModel CreateViewModel() => new(Context, Deps);

    /// <summary>曲を n 個入れた ViewModel を作る（a.mp3, b.mp3, ...）。</summary>
    public PlayerViewModel CreateWithTracks(int count)
    {
        PlayerViewModel vm = CreateViewModel();
        vm.AddFiles(Enumerable.Range(0, count).Select(i => TestPaths.Song(i)), playNow: false);
        return vm;
    }
}

/// <summary>テスト用のパス（OS に合わせた絶対パス）。</summary>
public static class TestPaths
{
    public static string Root { get; } = Path.Combine(Path.GetTempPath(), "player-tests");

    public static string Song(int index) => Path.Combine(Root, $"{(char)('a' + index)}.mp3");
}

/// <summary>サイン波を出す音源（イコライザーの確認用）。</summary>
public sealed class SineSource : ISampleProvider
{
    private readonly double _frequency;
    private long _n;

    public SineSource(double frequency, int sampleRate = 48000, int channels = 2)
    {
        _frequency = frequency;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        int channels = WaveFormat.Channels;
        for (int i = 0; i < buffer.Length; i += channels)
        {
            float v = (float)(0.25 * Math.Sin(2 * Math.PI * _frequency * _n++ / WaveFormat.SampleRate));
            for (int ch = 0; ch < channels && i + ch < buffer.Length; ch++)
            {
                buffer[i + ch] = v;
            }
        }

        return buffer.Length;
    }

    /// <summary>実効値（RMS）を測る。</summary>
    public static double Rms(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (float s in samples) sum += s * s;
        return Math.Sqrt(sum / samples.Length);
    }
}

/// <summary>フレーム番号を値にした有限の音（ch ごとに +1000 ずつずらす）。</summary>
public sealed class RampSource : ISampleProvider
{
    private long _frame;

    public RampSource(long totalFrames, int channels = 2)
    {
        TotalFrames = totalFrames;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, channels);
    }

    public long TotalFrames { get; }
    public long FramesRead => _frame;
    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        int channels = WaveFormat.Channels;
        int frames = (int)Math.Min(buffer.Length / channels, TotalFrames - _frame);
        for (int f = 0; f < frames; f++)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                buffer[f * channels + ch] = _frame + ch * 1000;
            }

            _frame++;
        }

        return frames * channels;
    }
}

/// <summary>送った失敗の報告を記録する。</summary>
public sealed class RecordingProblemReporter : MusicSoftware.Core.Diagnostics.IProblemReporter
{
    public List<MusicSoftware.Core.Diagnostics.ProblemReport> Reports { get; } = new();

    public void Report(MusicSoftware.Core.Diagnostics.ProblemReport report) => Reports.Add(report);
}

/// <summary>OS のメディア操作の窓口の偽物。知らせた曲を記録し、OS で押された操作を起こせる。</summary>
public sealed class FakeMediaSession : MusicSoftware.Audio.Platform.IMediaSession
{
    public event EventHandler<MusicSoftware.Audio.Platform.MediaCommand>? CommandReceived;

    public List<MusicSoftware.Audio.Platform.NowPlayingInfo> Updates { get; } = new();

    public bool HasSubscribers => CommandReceived is not null;

    public void Raise(MusicSoftware.Audio.Platform.MediaCommand command) => CommandReceived?.Invoke(this, command);

    public void Update(MusicSoftware.Audio.Platform.NowPlayingInfo info) => Updates.Add(info);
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
