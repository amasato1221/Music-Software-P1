using System.Net;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>各パート = 入力 ×（パート番号＋1）を返すモデル。呼ばれた回数を数える。</summary>
public sealed class FakeStemModel : IStemModel
{
    public FakeStemModel(int segmentLength = 64, int stemCount = 4)
    {
        SegmentLength = segmentLength;
        StemCount = stemCount;
    }

    public int SegmentLength { get; }
    public int StemCount { get; }
    public OnnxAccelerator Accelerator { get; set; } = OnnxAccelerator.Cpu;
    public Exception? FallbackReason { get; set; }
    public int Runs { get; private set; }
    public bool Disposed { get; private set; }

    /// <summary>この回数だけ動いたあと、次の Run で投げる例外</summary>
    public Exception? ThrowOnRun { get; set; }
    public int ThrowAfterRuns { get; set; }

    /// <summary>Run の中で呼ぶ処理（中止のテスト用）</summary>
    public Action<int>? OnRun { get; set; }

    /// <summary>パートごとの倍率（null ならパート番号＋1 倍。ボーカルなしの曲のテスト用）</summary>
    public Func<int, float>? StemGain { get; set; }

    public void Run(ReadOnlySpan<float> mix, Span<float> stems)
    {
        if (ThrowOnRun is not null && Runs >= ThrowAfterRuns)
        {
            throw ThrowOnRun;
        }

        Runs++;
        OnRun?.Invoke(Runs);
        int length = 2 * SegmentLength;
        for (int s = 0; s < StemCount; s++)
        {
            float gain = StemGain?.Invoke(s) ?? s + 1;
            for (int i = 0; i < length; i++)
            {
                stems[s * length + i] = mix[i] * gain;
            }
        }
    }

    public void Dispose() => Disposed = true;
}

/// <summary>配列から読み出す入力。1回に読む量を絞れる（途中で少なく返す場合の確認）。</summary>
public sealed class ArrayStereoSource(float[] left, float[] right, int maxPerRead = int.MaxValue) : IStereoSource
{
    private int _position;

    public int Reads { get; private set; }

    public int Read(Span<float> leftOut, Span<float> rightOut)
    {
        Reads++;
        int count = Math.Min(Math.Min(leftOut.Length, maxPerRead), left.Length - _position);
        left.AsSpan(_position, count).CopyTo(leftOut);
        right.AsSpan(_position, count).CopyTo(rightOut);
        _position += count;
        return count;
    }
}

/// <summary>書かれたパートをためておく出力先。</summary>
public sealed class RecordingSink : IStemSink
{
    public Dictionary<int, (List<float> Left, List<float> Right)> Stems { get; } = new();
    public List<int> WriteSizes { get; } = new();

    public void Write(int stem, ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        if (!Stems.TryGetValue(stem, out var data))
        {
            data = (new List<float>(), new List<float>());
            Stems[stem] = data;
        }

        data.Left.AddRange(left.ToArray());
        data.Right.AddRange(right.ToArray());
        if (stem == 0)
        {
            WriteSizes.Add(left.Length);
        }
    }
}

/// <summary>閉じたときに中身を受け取るメモリのストリーム。</summary>
public sealed class CapturingStream(Action<byte[]> onClose) : MemoryStream
{
    private bool _closed;

    protected override void Dispose(bool disposing)
    {
        if (!_closed)
        {
            _closed = true;
            onClose(ToArray());
        }

        base.Dispose(disposing);
    }
}

/// <summary>WAV のバイト列を読むデコーダー。</summary>
public sealed class MemoryWavDecoder : IAudioDecoder
{
    private readonly WaveFileReader _reader;
    private readonly ISampleProvider _samples;

    public MemoryWavDecoder(byte[] bytes)
    {
        _reader = new WaveFileReader(new MemoryStream(bytes));
        _samples = _reader.ToSampleProvider();
    }

    public WaveFormat WaveFormat => _samples.WaveFormat;
    public bool Disposed { get; private set; }

    public TimeSpan CurrentTime
    {
        get => _reader.CurrentTime;
        set => _reader.CurrentTime = value;
    }

    public TimeSpan TotalTime => _reader.TotalTime;

    public int Read(Span<float> buffer) => _samples.Read(buffer);

    public void Dispose()
    {
        Disposed = true;
        _reader.Dispose();
    }
}

/// <summary>決まった並びのサンプルを出すデコーダー（長さの表示は自由に決められる）。</summary>
public sealed class ArrayDecoder : IAudioDecoder
{
    private readonly float[] _samples;
    private int _position;

    public ArrayDecoder(float[] interleaved, int sampleRate = 44100, int channels = 2, TimeSpan? reportedLength = null)
    {
        _samples = interleaved;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
        TotalTime = reportedLength ?? TimeSpan.FromSeconds((double)interleaved.Length / channels / sampleRate);
    }

    public WaveFormat WaveFormat { get; }
    public TimeSpan TotalTime { get; }
    public bool Disposed { get; private set; }

    public TimeSpan CurrentTime
    {
        get => TimeSpan.FromSeconds((double)_position / WaveFormat.Channels / WaveFormat.SampleRate);
        set => _position = (int)(value.TotalSeconds * WaveFormat.SampleRate) * WaveFormat.Channels;
    }

    public int Read(Span<float> buffer)
    {
        int count = Math.Min(buffer.Length, _samples.Length - _position);
        _samples.AsSpan(_position, count).CopyTo(buffer);
        _position += count;
        return count;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>決まった応答を返す HTTP の偽物。</summary>
public sealed class FakeHttpHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<Uri?> Requests { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(respond(request, cancellationToken));
    }

    /// <summary>長さ（Content-Length）を付けない応答の本文</summary>
    public static HttpContent WithoutLength(byte[] bytes) => new StreamContent(new NonSeekableStream(bytes));

    public static HttpResponseMessage Ok(byte[] bytes, bool withLength = true) => new(HttpStatusCode.OK)
    {
        Content = withLength ? new ByteArrayContent(bytes) : WithoutLength(bytes),
    };

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}

/// <summary>パート分離のテスト用の部品一式（ファイルはメモリ上）。</summary>
public sealed class SeparationFixture
{
    public static readonly string Root = Path.Combine(Path.GetTempPath(), "stem-tests");
    public static readonly string ModelFolder = Path.Combine(Root, "models");
    public static readonly string SaveFolder = Path.Combine(Root, "パート分離");
    public static readonly string Song = Path.Combine(Root, "曲.mp3");

    public FakeDispatcher Dispatcher { get; } = new();
    public FakeDialogs Dialogs { get; } = new();
    public MemorySettingsStore Settings { get; } = new();
    public RecordingLogger Logger { get; } = new();
    public RecordingStatus Status { get; } = new();
    /// <summary>時間のかかる処理の一覧（Issue #181）</summary>
    public MusicSoftware.Core.Services.BackgroundTaskList Tasks { get; } = new();
    public FakeAudioOutput Output { get; } = new();
    public FakeTimeProvider Time { get; } = new();

    /// <summary>ファイル（パス → 中身）</summary>
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Directories { get; } = new(StringComparer.Ordinal);
    public List<string> Deleted { get; } = new();
    public List<string> DeletedDirectories { get; } = new();
    public List<(string From, string To)> Moves { get; } = new();
    public List<string> Opened { get; } = new();
    public List<string> OpenedModels { get; } = new();

    /// <summary>モデルを開くときに期待したパート数（OpenedModels と同じ順）</summary>
    public List<int> OpenedModelStems { get; } = new();

    /// <summary>モデルを開いたときの計算のしかた（開いた順）</summary>
    public List<OnnxComputeOptions> OpenedModelCompute { get; } = new();
    public List<IAudioDecoder> Decoders { get; } = new();

    /// <summary>分離元の曲として開くデコーダーを作る処理（パス → デコーダー）</summary>
    public Dictionary<string, Func<IAudioDecoder>> Sources { get; } = new(StringComparer.Ordinal);

    public Func<string, IStemModel> ModelFactory { get; set; } = _ => new FakeStemModel();
    public Func<string, bool>? OpenWriteThrows { get; set; }
    public Exception? DeleteThrows { get; set; }
    public Exception? DeleteDirectoryThrows { get; set; }
    public Exception? OpenDecoderThrows { get; set; }

    /// <summary>ファイルの大きさと更新日時（パス → 値。無ければ null を返す）</summary>
    public Dictionary<string, FileStamp> Stamps { get; } = new(StringComparer.Ordinal);

    /// <summary>フォルダの更新日時（無ければ最小値）</summary>
    public Dictionary<string, DateTime> DirectoryTimes { get; } = new(StringComparer.Ordinal);

    /// <summary>フォルダの列挙で投げる例外</summary>
    public Exception? EnumerateThrows { get; set; }

    /// <summary>フォルダの更新日時を読むときに投げる例外</summary>
    public Exception? DirectoryTimeThrows { get; set; }

    /// <summary>読み込みで投げる例外</summary>
    public Exception? OpenReadThrows { get; set; }
    public FakeHttpHandler? Http { get; set; }

    /// <summary>AI を動かす前の確認の結果（null なら問題なし）</summary>
    public string? RuntimeProblem { get; set; }

    /// <summary>トラックへの変換の部品（null なら変換は使えない）</summary>
    public (MusicSoftware.Player.Separation.Transcription.StemTrackConverterRegistry, MusicSoftware.Player.Separation.Transcription.TranscriptionServices)? TrackConversion { get; set; }

    /// <summary>ModeContext（共通ミキサーは偽物）</summary>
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
        FreeSpace = FreeSpace,
    };

    /// <summary>空き容量（既定は「分からない」＝確かめない）</summary>
    public FakeFreeSpace FreeSpace { get; } = new();

    public StemSeparationDependencies Deps => new()
    {
        OpenDecoder = OpenDecoder,
        ModelFolder = ModelFolder,
        DefaultSaveFolder = SaveFolder,
        OpenModel = (path, stems, compute) =>
        {
            OpenedModels.Add(path);
            OpenedModelStems.Add(stems);
            OpenedModelCompute.Add(compute);
            return ModelFactory(path);
        },
        CreateHttpClient = () => new HttpClient(Http ?? throw new InvalidOperationException("Http が未設定")),
        FileExists = Files.ContainsKey,
        DirectoryExists = Directories.Contains,
        CreateDirectory = path =>
        {
            // 本物と同じく、無い親のフォルダもまとめて作る
            for (string? dir = path; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
            {
                Directories.Add(dir);
            }
        },
        OpenWrite = path =>
        {
            if (OpenWriteThrows?.Invoke(path) == true)
            {
                throw new IOException("書けません: " + path);
            }

            return new CapturingStream(bytes => Files[path] = bytes);
        },
        DeleteFile = path =>
        {
            if (DeleteThrows is not null)
            {
                throw DeleteThrows;
            }

            Deleted.Add(path);
            Files.Remove(path);
        },
        DeleteEmptyDirectory = path =>
        {
            if (DeleteDirectoryThrows is not null)
            {
                throw DeleteDirectoryThrows;
            }

            DeletedDirectories.Add(path);
            Directories.Remove(path);
        },
        MoveFile = (from, to) =>
        {
            Moves.Add((from, to));
            Files[to] = Files[from];
            Files.Remove(from);
        },
        OpenInExplorer = Opened.Add,
        OpenRead = path =>
        {
            if (OpenReadThrows is not null)
            {
                throw OpenReadThrows;
            }

            return new MemoryStream(Files[path], writable: false);
        },
        EnumerateDirectories = folder =>
        {
            if (EnumerateThrows is not null)
            {
                throw EnumerateThrows;
            }

            return Directories.Where(d => Path.GetDirectoryName(d) == folder).ToList();
        },
        GetFileStamp = path => Stamps.TryGetValue(path, out FileStamp? stamp) ? stamp : null,
        GetDirectoryTimeUtc = path =>
        {
            if (DirectoryTimeThrows is not null)
            {
                throw DirectoryTimeThrows;
            }

            return DirectoryTimes.TryGetValue(path, out DateTime time) ? time : DateTime.MinValue;
        },
        CheckRuntime = () => RuntimeProblem,
        RunInBackground = action =>
        {
            action();
            return Task.CompletedTask;
        },
        Time = Time,
    };

    public string ModelPath => Path.Combine(ModelFolder, StemModelInfo.FileName);

    /// <summary>モデルを取得済みにする</summary>
    public void InstallModel() => Files[ModelPath] = new byte[] { 1 };

    /// <summary>6パート版のモデルの場所</summary>
    public string SixModelPath => Path.Combine(ModelFolder, StemModelInfo.SixFileName);

    /// <summary>6パート版のモデルを取得済みにする</summary>
    public void InstallSixModel() => Files[SixModelPath] = new byte[] { 1 };

    /// <summary>分離元の曲（44.1kHz ステレオ、frames フレーム、左=i/1000、右=-i/1000）を登録する</summary>
    public void AddSong(string path, int frames, TimeSpan? reportedLength = null)
    {
        Sources[path] = () => new ArrayDecoder(MakeStereo(frames), reportedLength: reportedLength);
    }

    public static float[] MakeStereo(int frames)
    {
        var data = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            data[i * 2] = (i % 1000) / 1000f;
            data[i * 2 + 1] = -(i % 1000) / 1000f;
        }

        return data;
    }

    /// <summary>WAV（float、ステレオ）のバイト列を作る（WaveFileWriter は渡したストリームを閉じない）</summary>
    public static byte[] MakeWav(float[] interleaved, int sampleRate = 44100, int channels = 2)
    {
        var stream = new MemoryStream();
        using (var writer = new WaveFileWriter(stream, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels)))
        {
            writer.WriteSamples(interleaved, 0, interleaved.Length);
        }

        return stream.ToArray();
    }

    /// <summary>WAV のバイト列から全サンプルを読む</summary>
    public static float[] ReadWav(byte[] bytes)
    {
        using var decoder = new MemoryWavDecoder(bytes);
        var list = new List<float>();
        var buffer = new float[4096];
        int read;
        while ((read = decoder.Read(buffer)) > 0)
        {
            list.AddRange(buffer.AsSpan(0, read).ToArray());
        }

        return list.ToArray();
    }

    /// <summary>ViewModel を作る（ふつうは窓を開いて操作するので、窓が開いている状態にする）</summary>
    public StemSeparationViewModel CreateViewModel(List<IReadOnlyList<string>>? added = null, Action? pause = null, bool windowOpen = true) =>
        new(Context, Deps, paths => added?.Add(paths), pause ?? (() => { }), TrackConversion) { IsWindowOpen = windowOpen };

    private IAudioDecoder OpenDecoder(string path)
    {
        if (OpenDecoderThrows is not null)
        {
            throw OpenDecoderThrows;
        }

        IAudioDecoder decoder = Sources.TryGetValue(path, out var make)
            ? make()
            : Files.TryGetValue(path, out byte[]? bytes) ? new MemoryWavDecoder(bytes) : throw new FileNotFoundException(path);
        Decoders.Add(decoder);
        return decoder;
    }
}
