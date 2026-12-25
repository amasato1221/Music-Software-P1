using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

/// <summary>
/// 決まった確からしさを返す採譜モデル。window の先頭の値 v（0 か 1）を見て、v が 1 の窓だけ
/// 指定した半音を、出力の 20～99 フレームで鳴らす（出だしは 20 フレーム目）。
/// </summary>
public sealed class FakeNoteModel : INotePosteriorModel
{
    public int Pitch { get; set; } = 39; // ノート番号 60
    public int Runs { get; private set; }
    public bool Disposed { get; private set; }
    public Action<int>? OnRun { get; set; }

    public void Run(ReadOnlySpan<float> window, Span<float> frames, Span<float> onsets)
    {
        Runs++;
        OnRun?.Invoke(Runs);
        frames.Clear();
        onsets.Clear();
        if (window[BasicPitch.OverlapSamples / 2] < 0.5f)
        {
            return;
        }

        for (int t = 20; t < 100; t++)
        {
            frames[t * BasicPitch.PitchCount + Pitch] = 0.9f;
        }

        onsets[20 * BasicPitch.PitchCount + Pitch] = 0.9f;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>決まったトラックを返す変換の方法（呼ばれた依頼を残す）。</summary>
public sealed class FakeConverter(string id, TrackImportKind kind = TrackImportKind.Notes, StemKind? defaultFor = null, bool usesAi = false)
    : IStemTrackConverter
{
    public string Id => id;
    public string DisplayName => id + " の表示名";
    public string ShortName => id;
    public TrackImportKind OutputKind => kind;
    public bool UsesAi => usesAi;
    public List<StemConversionRequest> Requests { get; } = new();
    public Exception? Throw { get; set; }
    public Action<CancellationToken>? OnConvert { get; set; }

    public bool IsDefaultFor(StemKind stem) => defaultFor == stem;

    public ImportedTrack Convert(StemConversionRequest request, IProgress<double>? progress, CancellationToken cancel)
    {
        Requests.Add(request);
        OnConvert?.Invoke(cancel);
        if (Throw is not null)
        {
            throw Throw;
        }

        progress?.Report(1);
        return kind == TrackImportKind.Audio
            ? new AudioTrackImport(StemTrackNames.For(request.Stem, this), request.FilePath)
            : new NoteTrackImport(StemTrackNames.For(request.Stem, this), null, false, [new ImportedNote(0, 1, 60, 100)]);
    }
}

/// <summary>モードの切替を残す。</summary>
public sealed class FakeNavigator : IModeNavigator
{
    public string CurrentModeId { get; private set; } = "player";
    public List<string> Switched { get; } = new();

    public void SwitchTo(string modeId)
    {
        Switched.Add(modeId);
        CurrentModeId = modeId;
    }
}

/// <summary>受け取ったトラックを残す受け取り先。</summary>
public sealed class FakeTrackSink : ITrackImportSink
{
    public HashSet<TrackImportKind> Kinds { get; } = [TrackImportKind.Notes];
    public List<TrackImportRequest> Requests { get; } = new();
    public TrackImportResult? Result { get; set; }

    public bool CanImport(TrackImportKind kind) => Kinds.Contains(kind);

    public TrackImportResult Import(TrackImportRequest request)
    {
        Requests.Add(request);
        return Result ?? new TrackImportResult(request.Tracks.Count, 0, $"{request.Tracks.Count} 個追加");
    }
}

/// <summary>トラックへの変換の画面のテスト用の部品一式。</summary>
public sealed class ConversionFixture
{
    public FakeDispatcher Dispatcher { get; } = new();
    public FakeDialogs Dialogs { get; } = new();
    public MemorySettingsStore Settings { get; } = new();
    public RecordingLogger Logger { get; } = new();
    public RecordingStatus Status { get; } = new();
    public FakeNavigator Navigator { get; } = new();
    public FakeTrackSink Sink { get; } = new();
    public StemSeparationSettings StemSettings { get; } = new();
    public int SaveCount { get; private set; }
    public string? RuntimeProblem { get; set; }
    public Dictionary<string, byte[]> Written { get; } = new();
    public Exception? OpenWriteThrows { get; set; }
    public Func<string, int, CancellationToken, float[]> ReadMono { get; set; } = (_, _, _) => new float[4096];

    /// <summary>裏のスレッドの処理（null ならその場で動かす）</summary>
    public Func<Action, Task>? Background { get; set; }

    public FakeConverter Drums { get; } = new("drums", defaultFor: StemKind.Drums);
    public FakeConverter Pitched { get; } = new("pitched", defaultFor: StemKind.Bass, usesAi: true);
    public FakeConverter Audio { get; } = new("audio", TrackImportKind.Audio);

    public ModeContext Context => new()
    {
        Dispatcher = Dispatcher,
        Dialogs = Dialogs,
        Settings = Settings,
        Logger = Logger,
        Status = Status,
        Navigator = Navigator,
        AudioOutput = null!,
        AudioInput = null!,
        MidiInput = null!,
        SynthesizerFactory = null!,
        PlaylistSink = null!,
        TrackImportSink = Sink,
    };

    /// <summary>使う一覧を差し替える（null なら偽物3つ）</summary>
    public StemTrackConverterRegistry? RegistryOverride { get; set; }

    public StemTrackConverterRegistry Registry()
    {
        if (RegistryOverride is not null)
        {
            return RegistryOverride;
        }

        var registry = new StemTrackConverterRegistry();
        registry.Register(Drums).Register(Pitched).Register(Audio);
        return registry;
    }

    public StemToTracksViewModel Create(params (StemKind Kind, string Path)[] stems)
    {
        if (stems.Length == 0)
        {
            stems = [(StemKind.Drums, "drums.wav"), (StemKind.Bass, "bass.wav")];
        }

        return new StemToTracksViewModel(Context, new StemTrackConversionOptions
        {
            Stems = stems,
            SongName = "曲",
            Registry = Registry(),
            Services = new TranscriptionServices { OpenNoteModel = () => new FakeNoteModel(), ReadMono = (p, r, c) => ReadMono(p, r, c) },
            Settings = StemSettings,
            SaveSettings = () => SaveCount++,
            CheckRuntime = () => RuntimeProblem,
            RunInBackground = action =>
            {
                if (Background is not null)
                {
                    return Background(action);
                }

                action();
                return Task.CompletedTask;
            },
            OpenWrite = path =>
            {
                if (OpenWriteThrows is not null)
                {
                    throw OpenWriteThrows;
                }

                return new CapturingStream(bytes => Written[path] = bytes);
            },
        });
    }
}
