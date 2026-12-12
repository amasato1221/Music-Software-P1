using System.Buffers;
using System.Threading.Channels;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Recorder.Recording;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Comping;

/// <summary>ループ録音中の今の位置（画面表示用）。</summary>
/// <param name="IsCountIn">カウントイン中か</param>
/// <param name="Take">録音中のテイク番号（カウントイン中は 1）</param>
/// <param name="Bar">ループ内の小節（1 から）</param>
/// <param name="Beat">小節内の拍（1 から）</param>
public readonly record struct LoopPosition(bool IsCountIn, int Take, int Bar, int Beat)
{
    /// <summary>入力のフレーム数から位置を求める。</summary>
    public static LoopPosition From(long elapsedFrames, long countInFrames, long loopFrames, long beatFrames, int beatsPerBar)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(loopFrames, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(beatFrames, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(beatsPerBar, 0);
        long frames = Math.Max(0, elapsedFrames);
        if (frames < countInFrames)
        {
            long beatIndex = frames / beatFrames;
            return new LoopPosition(true, 1, (int)(beatIndex / beatsPerBar) + 1, (int)(beatIndex % beatsPerBar) + 1);
        }

        long inLoop = frames - countInFrames;
        int take = (int)(inLoop / loopFrames) + 1;
        long beat = inLoop % loopFrames / beatFrames;
        return new LoopPosition(false, take, (int)(beat / beatsPerBar) + 1, (int)(beat % beatsPerBar) + 1);
    }
}

/// <summary>ループ録音の結果。</summary>
/// <param name="Folder">テイクフォルダ</param>
/// <param name="Takes">残したテイク</param>
/// <param name="Failure">書き込みエラー（なければ null）</param>
public sealed record TakeRecordingResult(string Folder, IReadOnlyList<TakeInfo> Takes, Exception? Failure);

/// <summary>
/// ループ録音。入力スレッドから Write で受け取ったサンプルをキューに入れ、裏のスレッドで1周ごとのテイク（WAV）に分けて書く。
/// </summary>
public sealed class TakeRecorder : IDisposable
{
    /// <summary>テイクの上限（メモリを使いすぎないため）</summary>
    public const int MaxTakes = 12;

    private readonly IRecorderFileSystem _files;
    private readonly object _lock = new();
    private Channel<(float[] Buffer, int Count)>? _queue;
    private Task? _writerTask;
    private TakeSplitter? _splitter;
    private WavTakeSink? _sink;
    private string? _folder;
    private int _inputChannels;
    private long _inputFrames;

    /// <summary>作成する。</summary>
    public TakeRecorder(IRecorderFileSystem files)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <summary>録音中か</summary>
    public bool IsRecording { get; private set; }

    /// <summary>録音を始めてから受け取った入力のフレーム数</summary>
    public long InputFrames => Interlocked.Read(ref _inputFrames);

    /// <summary>書き終えたテイクの数（裏のスレッドで増える）</summary>
    public int CompletedTakes => _sink?.KeptCount ?? 0;

    /// <summary>テイクの上限に達したか</summary>
    public bool IsFull => CompletedTakes >= MaxTakes;

    /// <summary>ループ録音を始める。</summary>
    /// <param name="folder">テイクフォルダ（作成済み）</param>
    /// <param name="settings">ループの設定（Normalized 済み）</param>
    /// <param name="format">ファイルの形式</param>
    /// <param name="inputChannels">入力のチャンネル数</param>
    /// <param name="autoLatencyMs">自動で補正する遅れ（出力の遅れ＋入力の遅れ、ミリ秒）。設定で自動補正がオフなら使わない</param>
    public void Start(string folder, LoopSettings settings, RecordingFormat format, int inputChannels, double autoLatencyMs = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(format);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(inputChannels, 0);
        lock (_lock)
        {
            if (IsRecording)
            {
                throw new InvalidOperationException("すでにループ録音中です。");
            }

            int rate = format.SampleRate;
            _sink = new WavTakeSink(_files, folder, format, inputChannels);
            _splitter = new TakeSplitter(
                inputChannels,
                settings.CountInFrames(rate) + settings.LatencyFrames(rate, autoLatencyMs),
                settings.LoopFrames(rate),
                MaxTakes,
                settings.BeatFrames(rate),
                _sink);
            _folder = folder;
            _inputChannels = inputChannels;
            Interlocked.Exchange(ref _inputFrames, 0);
            _queue = Channel.CreateUnbounded<(float[], int)>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
            _writerTask = Task.Run(() => WriteLoopAsync(_queue.Reader, _splitter));
            IsRecording = true;
        }
    }

    /// <summary>入力を渡す（入力スレッド）。録音中でなければ何もしない。</summary>
    public void Write(ReadOnlySpan<float> samples)
    {
        lock (_lock)
        {
            if (!IsRecording)
            {
                return;
            }

            float[] buffer = ArrayPool<float>.Shared.Rent(Math.Max(1, samples.Length));
            samples.CopyTo(buffer);
            _queue!.Writer.TryWrite((buffer, samples.Length));
            Interlocked.Add(ref _inputFrames, samples.Length / _inputChannels);
        }
    }

    /// <summary>録音を止めて、残したテイクを返す。録音中でなければ null。</summary>
    public async Task<TakeRecordingResult?> StopAsync()
    {
        Task? writerTask;
        lock (_lock)
        {
            if (!IsRecording)
            {
                return null;
            }

            IsRecording = false;
            _queue!.Writer.Complete();
            writerTask = _writerTask;
        }

        await writerTask!.ConfigureAwait(false);
        lock (_lock)
        {
            _splitter!.Finish();
            var result = new TakeRecordingResult(_folder!, _sink!.Kept.ToList(), _sink.Failure);
            _sink.Dispose();
            _queue = null;
            _writerTask = null;
            _splitter = null;
            return result;
        }
    }

    /// <inheritdoc />
    public void Dispose() => StopAsync().GetAwaiter().GetResult();

    private static async Task WriteLoopAsync(ChannelReader<(float[] Buffer, int Count)> reader, TakeSplitter splitter)
    {
        await foreach ((float[] buffer, int count) in reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                splitter.Feed(buffer.AsSpan(0, count));
            }
            finally
            {
                ArrayPool<float>.Shared.Return(buffer);
            }
        }
    }
}

/// <summary>テイクを take_NN.wav に書く。書き込みに失敗したら以降は書かない（Failure に残す）。</summary>
internal sealed class WavTakeSink : ITakeSink, IDisposable
{
    private readonly IRecorderFileSystem _files;
    private readonly string _folder;
    private readonly RecordingFormat _format;
    private readonly int _inputChannels;
    private readonly List<TakeInfo> _kept = new();
    private Stream? _stream;
    private WaveFileWriter? _writer;
    private float[] _scratch = Array.Empty<float>();
    private volatile int _keptCount;

    public WavTakeSink(IRecorderFileSystem files, string folder, RecordingFormat format, int inputChannels)
    {
        _files = files;
        _folder = folder;
        _format = format;
        _inputChannels = inputChannels;
    }

    /// <summary>残したテイク</summary>
    public IReadOnlyList<TakeInfo> Kept => _kept;

    /// <summary>残したテイクの数（他のスレッドから読む用）</summary>
    public int KeptCount => _keptCount;

    /// <summary>書き込みエラー</summary>
    public Exception? Failure { get; private set; }

    public void BeginTake(int index)
    {
        if (Failure is not null)
        {
            return;
        }

        try
        {
            _stream = _files.Create(Path.Combine(_folder, TakeFolder.TakeFileName(index)));
            _writer = new WaveFileWriter(_stream, _format.ToFileFormat());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail(ex);
        }
    }

    public void Write(ReadOnlySpan<float> samples)
    {
        if (_writer is null)
        {
            return;
        }

        int frames = samples.Length / _inputChannels;
        int needed = frames * _format.Channels;
        if (_scratch.Length < needed)
        {
            _scratch = new float[needed];
        }

        try
        {
            int count = ChannelMapper.Map(samples, _inputChannels, _scratch, _format.Channels);
            _writer.WriteSamples(_scratch, 0, count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail(ex);
        }
    }

    public void EndTake(int index, long frames, bool keep)
    {
        bool opened = _writer is not null;
        CloseFile();
        if (!opened)
        {
            return;
        }

        string path = Path.Combine(_folder, TakeFolder.TakeFileName(index));
        if (keep && Failure is null)
        {
            _kept.Add(new TakeInfo { Index = index, FileName = TakeFolder.TakeFileName(index), Frames = frames });
            _keptCount = _kept.Count;
            return;
        }

        try
        {
            _files.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 捨てるテイクのファイルが消せなくても、録音の結果には影響しない
        }
    }

    public void Dispose() => CloseFile();

    private void Fail(Exception ex)
    {
        // 失敗したら次のテイクを書き始めないので、ここに来るのは最初の失敗だけ
        Failure = ex;
        CloseFile();
    }

    private void CloseFile()
    {
        try
        {
            _writer?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failure ??= ex;
        }

        // WaveFileWriter は渡したストリームを閉じないことがあるため、ストリームも閉じる
        _stream?.Dispose();
        _writer = null;
        _stream = null;
    }
}
