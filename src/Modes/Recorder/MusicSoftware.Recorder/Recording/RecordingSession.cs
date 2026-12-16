using System.Buffers;
using System.Threading.Channels;
using MusicSoftware.Recorder.Platform;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Recording;

/// <summary>
/// 録音1回分。状態は 停止 → 録音中 ⇔ 一時停止 → 停止。
/// 音声スレッドから Write で受け取ったサンプルはキューに入れ、裏のスレッドで WAV に書く（詳細設計書 7.2）。
/// </summary>
public sealed class RecordingSession : IDisposable
{
    private readonly IRecorderFileSystem _files;
    private readonly object _lock = new();
    private Channel<(float[] Buffer, int Count)>? _queue;
    private Task? _writerTask;
    private WaveFileWriter? _writer;
    private Stream? _stream;
    private long _frames;
    private long _leadInFrames;
    private long _leadInRemaining;
    private volatile RecordingState _state = RecordingState.Stopped;
    private volatile bool _failed;

    /// <summary>作成する。</summary>
    public RecordingSession(IRecorderFileSystem files)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <summary>書き込みに失敗したとき発生する（裏のスレッドから呼ばれる）。</summary>
    public event EventHandler<Exception>? WriteFailed;

    /// <summary>今の状態</summary>
    public RecordingState State => _state;

    /// <summary>録音中のファイル（停止後は最後に録音したファイル）</summary>
    public string? FilePath { get; private set; }

    /// <summary>録音中の形式</summary>
    public RecordingFormat? Format { get; private set; }

    /// <summary>入力のチャンネル数</summary>
    public int InputChannels { get; private set; }

    /// <summary>最後の書き込みエラー（なければ null）</summary>
    public Exception? Failure { get; private set; }

    /// <summary>録音の頭で捨てるフレーム数（カウントインと遅れの分。Issue #178）</summary>
    public long LeadInFrames => Interlocked.Read(ref _leadInFrames);

    /// <summary>まだ捨てる残りのフレーム数（0 ならファイルに書いている）</summary>
    public long LeadInRemainingFrames => Interlocked.Read(ref _leadInRemaining);

    /// <summary>頭を捨てている途中（カウントイン中）か</summary>
    public bool IsInLeadIn => _state != RecordingState.Stopped && LeadInRemainingFrames > 0;

    /// <summary>録音した長さ（一時停止中の分は含まない）</summary>
    public TimeSpan Elapsed => Format is null ? TimeSpan.Zero : TimeSpan.FromSeconds(Interlocked.Read(ref _frames) / (double)Format.SampleRate);

    /// <summary>録音を始める。</summary>
    /// <param name="path">保存先</param>
    /// <param name="format">ファイルの形式</param>
    /// <param name="inputChannels">入力のチャンネル数（ファイルと違う場合は変換する）</param>
    /// <param name="leadInFrames">頭で捨てる入力のフレーム数（カウントインと遅れの分。0 なら最初から書く）</param>
    public void Start(string path, RecordingFormat format, int inputChannels, long leadInFrames = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(format);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(inputChannels, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(leadInFrames);
        lock (_lock)
        {
            if (_state != RecordingState.Stopped)
            {
                throw new InvalidOperationException("すでに録音中です。");
            }

            Stream stream = _files.Create(path);
            try
            {
                _writer = new WaveFileWriter(stream, format.ToFileFormat());
            }
            catch
            {
                stream.Dispose();
                throw;
            }

            _stream = stream;
            FilePath = path;
            Format = format;
            InputChannels = inputChannels;
            Failure = null;
            _failed = false;
            Interlocked.Exchange(ref _frames, 0);
            Interlocked.Exchange(ref _leadInFrames, leadInFrames);
            Interlocked.Exchange(ref _leadInRemaining, leadInFrames);
            _queue = Channel.CreateUnbounded<(float[], int)>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
            _writerTask = Task.Run(() => WriteLoopAsync(_queue.Reader, _writer));
            _state = RecordingState.Recording;
        }
    }

    /// <summary>一時停止する。録音中でなければ false。</summary>
    public bool Pause()
    {
        lock (_lock)
        {
            if (_state != RecordingState.Recording)
            {
                return false;
            }

            _state = RecordingState.Paused;
            return true;
        }
    }

    /// <summary>一時停止から再開する。一時停止中でなければ false。</summary>
    public bool Resume()
    {
        lock (_lock)
        {
            if (_state != RecordingState.Paused)
            {
                return false;
            }

            _state = RecordingState.Recording;
            return true;
        }
    }

    /// <summary>
    /// 入力のサンプルを受け取る（音声スレッド）。録音中のときだけキューに入れる。
    /// 配列は ArrayPool から借りて使い回す。
    /// </summary>
    public void Write(ReadOnlySpan<float> samples)
    {
        lock (_lock)
        {
            if (_state != RecordingState.Recording || _failed)
            {
                return;
            }

            int frames = samples.Length / InputChannels;
            long skip = Math.Min(_leadInRemaining, frames);
            if (skip > 0)
            {
                // カウントインと遅れの分は書かずに捨てる（途中で終われば残りから書く）
                Interlocked.Add(ref _leadInRemaining, -skip);
                frames -= (int)skip;
                samples = samples[((int)skip * InputChannels)..];
                if (frames == 0)
                {
                    return;
                }
            }

            int outChannels = Format!.Channels;
            float[] buffer = ArrayPool<float>.Shared.Rent(Math.Max(1, frames * outChannels));
            int count = ChannelMapper.Map(samples, InputChannels, buffer, outChannels);
            _queue!.Writer.TryWrite((buffer, count));
            Interlocked.Add(ref _frames, frames);
        }
    }

    /// <summary>停止してファイルを閉じる。停止中なら null。</summary>
    /// <returns>保存したファイル</returns>
    public async Task<string?> StopAsync()
    {
        Task? writerTask;
        lock (_lock)
        {
            if (_state == RecordingState.Stopped)
            {
                return null;
            }

            _state = RecordingState.Stopped;
            _queue!.Writer.Complete();
            writerTask = _writerTask;
        }

        await writerTask!.ConfigureAwait(false);   // 書き込みの例外は中で受け止めるので、ここでは例外にならない
        lock (_lock)
        {
            // WaveFileWriter は渡したストリームを閉じないことがあるため、ストリームも閉じる（Windows でファイルが使用中のまま残らないように）
            _writer!.Dispose();
            _stream!.Dispose();
            _writer = null;
            _stream = null;
            _queue = null;
            _writerTask = null;
        }

        return FilePath;
    }

    /// <summary>録音中なら停止して閉じる。</summary>
    public void Dispose() => StopAsync().GetAwaiter().GetResult();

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
                WriteFailed?.Invoke(this, ex);
            }
            finally
            {
                ArrayPool<float>.Shared.Return(buffer);
            }
        }
    }
}
