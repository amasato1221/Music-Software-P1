using NAudio.Wave;

namespace MusicSoftware.AudioEdit.Audio;

/// <summary>
/// 試聴用の再生器。共通ミキサーにつないだまま、<see cref="Play"/> で音を差し替えて鳴らす。
/// 操作は UI スレッド、<see cref="Read"/> は音声スレッドから呼ばれるため、状態はロックで守る。
/// </summary>
public sealed class ClipPlayer : ISampleProvider
{
    private readonly object _lock = new();
    private AudioClip? _clip;
    private int _position;
    private bool _playing;

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(AudioClip.SampleRate, AudioClip.Channels);

    /// <summary>再生中か（最後まで鳴ると false になる）</summary>
    public bool IsPlaying
    {
        get
        {
            lock (_lock)
            {
                return _playing;
            }
        }
    }

    /// <summary>今の再生位置（フレーム）</summary>
    public int PositionFrame
    {
        get
        {
            lock (_lock)
            {
                return _position;
            }
        }
    }

    /// <summary>今鳴らしている音（なければ null）</summary>
    public AudioClip? Clip
    {
        get
        {
            lock (_lock)
            {
                return _clip;
            }
        }
    }

    /// <summary>音を差し替えて、指定位置から鳴らす。位置は音の範囲に収める。</summary>
    public void Play(AudioClip clip, int startFrame)
    {
        ArgumentNullException.ThrowIfNull(clip);
        lock (_lock)
        {
            _clip = clip;
            _position = Math.Clamp(startFrame, 0, clip.FrameCount);
            _playing = _position < clip.FrameCount;
        }
    }

    /// <summary>止める（位置はそのまま）。</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _playing = false;
        }
    }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int count = buffer.Length;
        lock (_lock)
        {
            int written = 0;
            if (_playing)
            {
                // 鳴らしているときは必ず音がある（Play で設定される）
                AudioClip clip = _clip!;
                ReadOnlySpan<float> data = clip.AsSpan();
                int available = data.Length - _position * AudioClip.Channels;
                written = Math.Min(count - count % AudioClip.Channels, available);
                data.Slice(_position * AudioClip.Channels, written).CopyTo(buffer);
                _position += written / AudioClip.Channels;
                if (_position >= clip.FrameCount)
                {
                    _playing = false;
                }
            }

            // ミキサーから外れないよう、鳴らさない部分は無音で埋めて常に要求どおり返す
            buffer[written..].Clear();
            return count;
        }
    }
}
