using System.Buffers;
using System.Threading.Channels;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Recording;

/// <summary>録音を終えたときの結果。</summary>
/// <param name="FilePath">保存したファイル</param>
/// <param name="StartTick">クリップを置く位置（ティック）</param>
/// <param name="Frames">書いたフレーム数</param>
/// <param name="SampleRate">サンプリング周波数</param>
public sealed record RecordedAudioTake(string FilePath, long StartTick, long Frames, int SampleRate)
{
    /// <summary>長さ（秒）</summary>
    public double DurationSeconds => (double)Frames / SampleRate;
}

/// <summary>
/// シーケンサーの音声トラックへの録音1回分（Issue #115）。
/// 入力の音を受け取り、再生位置が録音の開始位置を過ぎてから WAV に書く（カウントイン中の音は捨てる）。
/// 遅れの補正の分だけ最初の音を捨てて前へずらし、終わりの位置（ループ範囲）が決まっていれば、その長さで自動で止まる。
/// Write は音声スレッド、それ以外は UI スレッドから呼ばれるため、ロックで守る。ファイルへの書き込みは裏のスレッドで行う。
/// </summary>
public sealed class AudioTrackRecorder : IDisposable
{
    /// <summary>遅れの補正の最大（ミリ秒）</summary>
    public const int MaxLatencyMs = 500;

    private readonly Func<string, Stream> _createFile;
    private readonly Action<string> _deleteFile;
    private readonly object _lock = new();
    private Channel<(float[] Buffer, int Count)>? _queue;
    private Task? _writerTask;
    private WaveFileWriter? _writer;
    private Stream? _stream;
    private int _channels;
    private double _ticksPerFrame;
    private long _latencyFrames;
    private long? _targetFrames;
    private long _maxFrames;
    private long _rawFrames;
    private long _writtenFrames;
    private bool _recording;
    private bool _started;
    private bool _ended;
    private float _peak;
    private volatile bool _failed;

    /// <summary>実際のファイルに書く録音を作る。</summary>
    public AudioTrackRecorder()
        : this(CreatePhysicalFile, DeletePhysicalFile)
    {
    }

    /// <summary>ファイルの作成と削除を指定して作る（テスト用）。</summary>
    /// <param name="createFile">書き込み用に開く（フォルダの作成も行う）</param>
    /// <param name="deleteFile">何も録れなかったときにファイルを消す</param>
    public AudioTrackRecorder(Func<string, Stream> createFile, Action<string> deleteFile)
    {
        _createFile = createFile ?? throw new ArgumentNullException(nameof(createFile));
        _deleteFile = deleteFile ?? throw new ArgumentNullException(nameof(deleteFile));
    }

    /// <summary>
    /// 終わりの位置（または長さの上限）まで録り終えたときに1回だけ発生する（音声スレッドから呼ばれる）。
    /// 受け取った側は UI スレッドで <see cref="Stop"/> を呼ぶ。
    /// </summary>
    public event EventHandler? EndReached;

    /// <summary>録音中か（開始位置の前のカウントイン中も含む）</summary>
    public bool IsRecording
    {
        get
        {
            lock (_lock)
            {
                return _recording;
            }
        }
    }

    /// <summary>録音中のファイル</summary>
    public string? FilePath { get; private set; }

    /// <summary>クリップを置く位置（ティック）</summary>
    public long StartTick { get; private set; }

    /// <summary>サンプリング周波数</summary>
    public int SampleRate { get; private set; }

    /// <summary>書いたフレーム数</summary>
    public long WrittenFrames => Interlocked.Read(ref _writtenFrames);

    /// <summary>書き込みに失敗したときの例外（なければ null）</summary>
    public Exception? Failure { get; private set; }

    /// <summary>
    /// 録音を始める。ファイルはここで作る（作れなければ例外）。
    /// </summary>
    /// <param name="path">保存先</param>
    /// <param name="sampleRate">入力のサンプリング周波数</param>
    /// <param name="channels">入力のチャンネル数（ファイルも同じ）</param>
    /// <param name="startTick">録り始める位置（ティック、クリップを置く位置）</param>
    /// <param name="endTick">録り終える位置（null なら止めるまで）。開始位置以下は指定できない</param>
    /// <param name="ticksPerFrame">入力1フレームあたりのティック（テンポから決まる）</param>
    /// <param name="latencyMs">遅れの補正（ミリ秒、0～<see cref="MaxLatencyMs"/> に丸める）</param>
    /// <param name="maxSeconds">長さの上限（秒）</param>
    public void Start(string path, int sampleRate, int channels, long startTick, long? endTick, double ticksPerFrame, int latencyMs, double maxSeconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(channels, 0);
        if (!(ticksPerFrame > 0) || double.IsInfinity(ticksPerFrame))
        {
            throw new ArgumentOutOfRangeException(nameof(ticksPerFrame));
        }

        if (endTick is long end && end <= startTick)
        {
            throw new ArgumentOutOfRangeException(nameof(endTick), "終わりの位置は開始位置より後にしてください。");
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxSeconds, 0);
        lock (_lock)
        {
            if (_recording)
            {
                throw new InvalidOperationException("すでに録音中です。");
            }

            Stream stream = _createFile(path);
            try
            {
                _writer = new WaveFileWriter(stream, new WaveFormat(sampleRate, 24, channels));
            }
            catch
            {
                stream.Dispose();
                throw;
            }

            _stream = stream;
            FilePath = path;
            StartTick = startTick;
            SampleRate = sampleRate;
            Failure = null;
            _failed = false;
            _channels = channels;
            _ticksPerFrame = ticksPerFrame;
            _latencyFrames = LatencyFrames(latencyMs, sampleRate);
            _maxFrames = (long)Math.Floor(maxSeconds * sampleRate);
            _targetFrames = endTick is long e ? (long)Math.Round((e - startTick) / ticksPerFrame) + _latencyFrames : null;
            _rawFrames = 0;
            Interlocked.Exchange(ref _writtenFrames, 0);
            _started = false;
            _ended = false;
            _peak = 0;
            _queue = Channel.CreateUnbounded<(float[], int)>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
            ChannelReader<(float[], int)> reader = _queue.Reader;
            WaveFileWriter writer = _writer;
            _writerTask = Task.Run(() => WriteLoopAsync(reader, writer));
            _recording = true;
        }
    }

    /// <summary>遅れの補正（ミリ秒）をフレーム数にする。範囲外は 0～<see cref="MaxLatencyMs"/> に丸める。</summary>
    public static long LatencyFrames(int latencyMs, int sampleRate) =>
        (long)Math.Round(Math.Clamp(latencyMs, 0, MaxLatencyMs) / 1000.0 * sampleRate);

    /// <summary>
    /// 入力の音を受け取る（音声スレッド）。<paramref name="positionTick"/> はこの音を受け取った時点の再生位置で、
    /// 受け取った音の最後のフレームに当たるとみなす。開始位置より前の分は捨てる。
    /// </summary>
    /// <param name="samples">入力（インターリーブ）</param>
    /// <param name="positionTick">今の再生位置（カウントイン中は負）</param>
    public void Write(ReadOnlySpan<float> samples, long positionTick)
    {
        bool reachedEnd = false;
        lock (_lock)
        {
            if (!_recording || _ended)
            {
                return;
            }

            int frames = samples.Length / _channels;
            _peak = Math.Max(_peak, Peak(samples));
            int offset = 0;
            if (!_started)
            {
                if (positionTick <= StartTick)
                {
                    return;
                }

                // この塊の最初のフレームの位置から、開始位置に当たるフレームを求める
                double bufferStart = positionTick - (frames * _ticksPerFrame);
                offset = (int)Math.Clamp(Math.Round((StartTick - bufferStart) / _ticksPerFrame), 0, frames);
                _started = true;
            }

            long available = frames - offset;
            long limit = Math.Min(_targetFrames ?? long.MaxValue, _maxFrames + _latencyFrames);
            available = Math.Min(available, limit - _rawFrames);
            long skip = Math.Min(Math.Max(0, _latencyFrames - _rawFrames), available);
            long write = available - skip;
            if (write > 0 && !_failed)
            {
                int start = (int)(offset + skip) * _channels;
                int count = (int)write * _channels;
                float[] buffer = ArrayPool<float>.Shared.Rent(count);
                samples.Slice(start, count).CopyTo(buffer);
                _queue!.Writer.TryWrite((buffer, count));
                Interlocked.Add(ref _writtenFrames, write);
            }

            _rawFrames += available;
            if (_rawFrames >= limit)
            {
                _ended = true;
                reachedEnd = true;
            }
        }

        if (reachedEnd)
        {
            EndReached?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>前回から今までに受け取った音の最大の大きさ（0～1）を返し、0 に戻す（レベル表示用）。</summary>
    public float TakePeak()
    {
        lock (_lock)
        {
            float peak = Math.Min(1f, _peak);
            _peak = 0;
            return peak;
        }
    }

    /// <summary>
    /// 録音を止めてファイルを閉じる。何も録れなかった（または書き込みに失敗した）ときはファイルを消して null を返す。
    /// 録音中でなければ null。
    /// </summary>
    public RecordedAudioTake? Stop()
    {
        Task? writerTask;
        lock (_lock)
        {
            if (!_recording)
            {
                return null;
            }

            _recording = false;
            _queue!.Writer.Complete();
            writerTask = _writerTask;
        }

        // 書き込みの例外は中で受け止めるので、ここでは例外にならない
        writerTask!.GetAwaiter().GetResult();
        lock (_lock)
        {
            // WaveFileWriter は渡したストリームを閉じないことがあるため、ストリームも閉じる
            try
            {
                _writer!.Dispose();
            }
            catch (IOException ex)
            {
                // 最後の見出しを書けなかった（ディスクがいっぱいなど）。ファイルは使えないので失敗として扱う
                Failure ??= ex;
            }
            finally
            {
                _stream!.Dispose();
            }

            _writer = null;
            _stream = null;
            _queue = null;
            _writerTask = null;
        }

        string path = FilePath!;
        long frames = WrittenFrames;
        if (frames > 0 && Failure is null)
        {
            return new RecordedAudioTake(path, StartTick, frames, SampleRate);
        }

        try
        {
            _deleteFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 空のファイルが残るだけなので、消せなくても続ける
        }

        return null;
    }

    /// <summary>録音中なら止める（ファイルは残す）。</summary>
    public void Dispose() => Stop();

    private static float Peak(ReadOnlySpan<float> samples)
    {
        float peak = 0;
        foreach (float s in samples)
        {
            float a = Math.Abs(s);
            if (a > peak)
            {
                peak = a;
            }
        }

        return peak;
    }

    private async Task WriteLoopAsync(ChannelReader<(float[] Buffer, int Count)> reader, WaveFileWriter writer)
    {
        await foreach ((float[] buffer, int count) in reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                if (!_failed)
                {
                    writer.WriteSamples(buffer, 0, count);
                }
            }
            catch (Exception ex)
            {
                // ディスクがいっぱいなど。裏のスレッドで止まらないよう、どんな例外でも以降は書かずに停止まで受け流す
                _failed = true;
                Failure = ex;
            }
            finally
            {
                ArrayPool<float>.Shared.Return(buffer);
            }
        }
    }

    private static Stream CreatePhysicalFile(string path)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
        }

        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
    }

    private static void DeletePhysicalFile(string path) => File.Delete(path);
}
