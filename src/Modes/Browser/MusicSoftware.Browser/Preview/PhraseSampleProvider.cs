using MusicSoftware.Audio.Abstractions;
using NAudio.Wave;

namespace MusicSoftware.Browser.Preview;

/// <summary>
/// 楽器で短いフレーズ（1音ずつ順に）を鳴らす。最後の音の余韻のあと 0 を返して終わる（ミキサーから外れる）。
/// ノートの出し入れはサンプル数で数えるため、時間がずれない。
/// </summary>
public sealed class PhraseSampleProvider : ISampleProvider
{
    private readonly ISynthesizer _synth;
    private readonly IReadOnlyList<int> _notes;
    private readonly long _noteFrames;
    private readonly long _gateFrames;
    private readonly long _totalFrames;
    private long _position;

    /// <summary>作成する。</summary>
    /// <param name="synth">楽器</param>
    /// <param name="notes">鳴らすノート番号（順に鳴らす）</param>
    /// <param name="noteSeconds">1音の長さ（秒）</param>
    /// <param name="tailSeconds">最後の音のあとの余韻（秒）</param>
    public PhraseSampleProvider(ISynthesizer synth, IReadOnlyList<int> notes, double noteSeconds = 0.35, double tailSeconds = 1.0)
    {
        _synth = synth ?? throw new ArgumentNullException(nameof(synth));
        _notes = notes ?? throw new ArgumentNullException(nameof(notes));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(noteSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(tailSeconds);
        int rate = synth.WaveFormat.SampleRate;
        _noteFrames = Math.Max(1, (long)(noteSeconds * rate));

        // 音と音の間に少し隙間をあけ、同じ音が続いても区切って聞こえるようにする
        _gateFrames = Math.Max(1, _noteFrames * 9 / 10);
        _totalFrames = (_noteFrames * notes.Count) + (long)(tailSeconds * rate);
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat => _synth.WaveFormat;

    /// <summary>鳴らし終わったか</summary>
    public bool IsFinished => _position >= _totalFrames;

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int channels = WaveFormat.Channels;
        int written = 0;
        while (written + channels <= buffer.Length && _position < _totalFrames)
        {
            FireEvents(_position);
            long untilEvent = NextEventFrame(_position) - _position;
            int frames = (int)Math.Min(untilEvent, (buffer.Length - written) / channels);
            int read = _synth.Read(buffer.Slice(written, frames * channels));
            written += read;
            _position += read / channels;
            if (read < frames * channels)
            {
                // 楽器が途中までしか返さなかったら、ここで終える
                break;
            }
        }

        if (_position >= _totalFrames)
        {
            _synth.AllNotesOff();
        }

        return written;
    }

    /// <summary>この位置で起きる NoteOn / NoteOff を出す。</summary>
    private void FireEvents(long frame)
    {
        long index = frame / _noteFrames;
        long offset = frame % _noteFrames;
        if (index >= _notes.Count)
        {
            return;
        }

        if (offset == 0)
        {
            _synth.NoteOn(_notes[(int)index], 0.8f);
        }
        else if (offset == _gateFrames)
        {
            _synth.NoteOff(_notes[(int)index]);
        }
    }

    /// <summary>次に何か起きる位置（なければ最後の位置）。</summary>
    private long NextEventFrame(long frame)
    {
        long index = frame / _noteFrames;
        if (index >= _notes.Count)
        {
            return _totalFrames;
        }

        long start = index * _noteFrames;
        long offset = frame - start;
        return offset < _gateFrames ? start + _gateFrames : start + _noteFrames;
    }
}
