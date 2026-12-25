using System.Collections.Concurrent;
using NAudio.Wave;

namespace MusicSoftware.Synth.Engine;

/// <summary>音源の出力を受け取る口（音声スレッドから呼ばれる）。</summary>
public interface ISampleTap
{
    /// <summary>出力した左右交互のサンプル（最終の音量・パンをかけたもの）。</summary>
    void Write(ReadOnlySpan<float> samples);
}

/// <summary>録音を止めた結果。</summary>
/// <param name="FilePath">保存した WAV（音が入っていなかったときは null。ファイルは消してある）</param>
/// <param name="Seconds">長さ（秒）</param>
public sealed record SynthRecording(string? FilePath, double Seconds);

/// <summary>
/// シンセの音を WAV（32bit 浮動小数点・48 kHz・ステレオ）に録る（Issue #187）。
/// 音声スレッドでは写しを列に積むだけにし、ファイルへの書き込みは別のスレッドで行う。
/// 録り始めの無音（<see cref="SilenceThreshold"/> 未満）は書かない。
/// </summary>
public sealed class SynthAudioRecorder : ISampleTap, IDisposable
{
    /// <summary>無音とみなす大きさ</summary>
    public const float SilenceThreshold = 1e-4f;

    /// <summary>書き込み待ちにためておける塊の数（約20秒分。超えた分は捨てる）</summary>
    internal const int MaxQueuedChunks = 2000;

    private readonly Func<string, Stream> _openWrite;
    private readonly Action<string> _deleteFile;
    private BlockingCollection<float[]>? _queue;
    private Thread? _writerThread;
    private WaveFileWriter? _writer;
    private Stream? _stream;
    private string? _path;
    private long _samplesWritten;
    private Exception? _writeError;
    private volatile bool _started;
    private volatile bool _dropped;

    /// <summary>作成する。</summary>
    /// <param name="openWrite">書き込み先を開く処理（null ならファイルを作る）</param>
    /// <param name="deleteFile">ファイルを消す処理（null なら File.Delete）</param>
    public SynthAudioRecorder(Func<string, Stream>? openWrite = null, Action<string>? deleteFile = null)
    {
        _openWrite = openWrite ?? (path => new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read));
        _deleteFile = deleteFile ?? File.Delete;
    }

    /// <summary>形式（48 kHz・ステレオ・32bit 浮動小数点）</summary>
    public static WaveFormat Format { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SynthEngine.SampleRate, 2);

    /// <summary>直前の録音で、書き込みが追いつかず捨てた音があったか</summary>
    public bool DroppedSamples => _dropped;

    /// <summary>録音中か</summary>
    public bool IsRecording => _queue is not null;

    /// <summary>
    /// 録り始める。録音中なら何もしない。
    /// </summary>
    /// <param name="path">保存先の WAV</param>
    public void Start(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (IsRecording)
        {
            return;
        }

        _stream = _openWrite(path);
        _writer = new WaveFileWriter(_stream, Format);
        _path = path;
        _samplesWritten = 0;
        _writeError = null;
        _started = false;
        _dropped = false;
        var queue = new BlockingCollection<float[]>(MaxQueuedChunks);
        WaveFileWriter writer = _writer;
        _writerThread = new Thread(() => WriteLoop(queue, writer)) { IsBackground = true, Name = "シンセの録音" };
        _queue = queue;
        _writerThread.Start();
    }

    /// <inheritdoc />
    public void Write(ReadOnlySpan<float> samples)
    {
        BlockingCollection<float[]>? queue = _queue;
        if (queue is null)
        {
            return;
        }

        if (!_started)
        {
            // 鳴り始めるまでは書かない（左右の組の頭から）
            int first = FirstAudible(samples);
            if (first < 0)
            {
                return;
            }

            _started = true;
            samples = samples[(first - first % 2)..];
        }

        if (!TryEnqueue(queue, samples.ToArray()))
        {
            _dropped = true;
        }
    }

    /// <summary>
    /// 止めて保存する。音が入っていなければファイルを消す。録音中でなければ null。
    /// 書き込みに失敗していたら、その例外を投げる（ファイルは消す）。
    /// </summary>
    public SynthRecording? Stop()
    {
        BlockingCollection<float[]>? queue = _queue;
        if (queue is null)
        {
            return null;
        }

        _queue = null;
        queue.CompleteAdding();
        _writerThread!.Join();
        Exception? error = _writeError;
        error = Close(_writer!, error);
        error = Close(_stream!, error);
        string path = _path!;
        double seconds = _samplesWritten / 2.0 / SynthEngine.SampleRate;
        _writer = null;
        _stream = null;
        _writerThread = null;

        if (error is not null || _samplesWritten == 0)
        {
            TryDelete(path);
            if (error is not null)
            {
                throw new IOException("録音を書き込めませんでした。", error);
            }

            return new SynthRecording(null, 0);
        }

        return new SynthRecording(path, seconds);
    }

    /// <summary>録音中なら止める（保存はするが結果は使わない）。</summary>
    public void Dispose()
    {
        try
        {
            Stop();
        }
        catch (IOException)
        {
            // 閉じるときの失敗は無視する
        }
    }

    /// <summary>
    /// 書き込み待ちに積む。列がいっぱい（書き込みが追いつかない）なら false。
    /// 止めた直後（受け付けを終えた列）に届いた分は、捨てて true（取りこぼしではないため）。
    /// </summary>
    internal static bool TryEnqueue(BlockingCollection<float[]> queue, float[] chunk)
    {
        try
        {
            return queue.TryAdd(chunk);
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>最初に無音でなくなる位置（なければ -1）。</summary>
    internal static int FirstAudible(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            if (Math.Abs(samples[i]) >= SilenceThreshold)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>閉じる。失敗したら、まだ失敗がなければその例外を返す。</summary>
    private static Exception? Close(IDisposable target, Exception? error)
    {
        try
        {
            target.Dispose();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or ObjectDisposedException)
        {
            error ??= ex;
        }

        return error;
    }

    private void TryDelete(string path)
    {
        try
        {
            _deleteFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 消せなくても続ける
        }
    }

    private void WriteLoop(BlockingCollection<float[]> queue, WaveFileWriter writer)
    {
        foreach (float[] chunk in queue.GetConsumingEnumerable())
        {
            if (_writeError is not null)
            {
                continue;
            }

            try
            {
                writer.WriteSamples(chunk, 0, chunk.Length);
                _samplesWritten += chunk.Length;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or ObjectDisposedException)
            {
                _writeError = ex;
            }
        }
    }
}
