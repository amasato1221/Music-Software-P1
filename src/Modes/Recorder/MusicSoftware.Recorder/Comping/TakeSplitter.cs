namespace MusicSoftware.Recorder.Comping;

/// <summary>分けたテイクの書き出し先。</summary>
public interface ITakeSink
{
    /// <summary>テイクを書き始める（index は 1 から）。</summary>
    void BeginTake(int index);

    /// <summary>今のテイクにサンプル（入力のチャンネル数のインターリーブ）を書く。</summary>
    void Write(ReadOnlySpan<float> samples);

    /// <summary>テイクを書き終えた。keep が false なら短すぎるので捨てる。</summary>
    void EndTake(int index, long frames, bool keep);
}

/// <summary>
/// ループ録音の入力を、ループ1周ごとのテイクに分ける。
/// 最初の skipFrames（カウントイン＋遅れ補正）は捨てる。最後の途中までのテイクは minKeepFrames 以上なら残す。
/// スレッドに安全ではない（TakeRecorder の書き込みスレッドだけから使う）。
/// </summary>
public sealed class TakeSplitter
{
    private readonly int _channels;
    private readonly long _loopFrames;
    private readonly int _maxTakes;
    private readonly long _minKeepFrames;
    private readonly ITakeSink _sink;
    private long _skipRemaining;
    private long _takeFrames;
    private bool _inTake;
    private bool _finished;

    /// <summary>作成する。</summary>
    /// <param name="channels">入力のチャンネル数</param>
    /// <param name="skipFrames">頭で捨てるフレーム数</param>
    /// <param name="loopFrames">ループ1周のフレーム数</param>
    /// <param name="maxTakes">テイクの上限（超えた入力は捨てる）</param>
    /// <param name="minKeepFrames">途中で止めたテイクを残す最小のフレーム数</param>
    /// <param name="sink">書き出し先</param>
    public TakeSplitter(int channels, long skipFrames, long loopFrames, int maxTakes, long minKeepFrames, ITakeSink sink)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(channels, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(skipFrames);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(loopFrames, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxTakes, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(minKeepFrames);
        _channels = channels;
        _skipRemaining = skipFrames;
        _loopFrames = loopFrames;
        _maxTakes = maxTakes;
        _minKeepFrames = minKeepFrames;
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
    }

    /// <summary>書き終えた（残した）テイクの数</summary>
    public int CompletedTakes { get; private set; }

    /// <summary>今書いているテイクの番号（書いていなければ 0）</summary>
    public int CurrentTake => _inTake ? CompletedTakes + 1 : 0;

    /// <summary>今のテイクに書いたフレーム数</summary>
    public long CurrentTakeFrames => _takeFrames;

    /// <summary>テイクの上限に達したか</summary>
    public bool IsFull => CompletedTakes >= _maxTakes;

    /// <summary>入力を渡す（チャンネル数の倍数でない端数は捨てる）。</summary>
    public void Feed(ReadOnlySpan<float> samples)
    {
        if (_finished)
        {
            return;
        }

        int frames = samples.Length / _channels;
        int offset = 0;
        if (_skipRemaining > 0)
        {
            int skip = (int)Math.Min(_skipRemaining, frames);
            _skipRemaining -= skip;
            offset = skip;
        }

        while (offset < frames && !IsFull)
        {
            if (!_inTake)
            {
                _inTake = true;
                _takeFrames = 0;
                _sink.BeginTake(CompletedTakes + 1);
            }

            int count = (int)Math.Min(frames - offset, _loopFrames - _takeFrames);
            _sink.Write(samples.Slice(offset * _channels, count * _channels));
            _takeFrames += count;
            offset += count;
            if (_takeFrames == _loopFrames)
            {
                EndCurrent(keep: true);
            }
        }
    }

    /// <summary>録音を終える。途中のテイクは minKeepFrames 以上なら残す。</summary>
    public void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        if (_inTake)
        {
            // テイクを書き始めたときは必ず1フレーム以上書いている
            EndCurrent(_takeFrames >= _minKeepFrames);
        }
    }

    private void EndCurrent(bool keep)
    {
        int index = CompletedTakes + 1;
        long frames = _takeFrames;
        _inTake = false;
        _takeFrames = 0;
        if (keep)
        {
            CompletedTakes++;
        }

        _sink.EndTake(index, frames, keep);
    }
}
