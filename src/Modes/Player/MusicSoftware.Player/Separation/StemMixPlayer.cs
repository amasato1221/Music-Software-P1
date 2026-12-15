using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Player.Playback;
using NAudio.Wave;

namespace MusicSoftware.Player.Separation;

/// <summary>
/// 分離したパートを同時に再生する。パートごとの音量（ミュート・ソロを反映した値）をかけて混ぜ、共通ミキサーへ流す。
/// 一時停止中も共通ミキサーからは外さない（無音を返す）。
/// 混ぜた音はプレイヤーと同じ <see cref="SpeedPitchSampleProvider"/> に通し、速度（0.5～2倍）とキー（±12半音）を変えられる（標準のときは元の音のまま）。
/// </summary>
public sealed class StemMixPlayer : IDisposable
{
    /// <summary>共通ミキサーに表示する名前</summary>
    public const string SourceName = "パート分離";

    private readonly IAudioOutput _output;
    private readonly Func<string, IAudioDecoder> _openDecoder;
    private readonly object _sync = new();
    private IAudioDecoder[] _decoders = Array.Empty<IAudioDecoder>();
    private float[] _gains = Array.Empty<float>();
    private float[] _temp = Array.Empty<float>();
    private IDisposable? _registration;
    private SpeedPitchSampleProvider? _speedPitch;
    private int _semitones;
    private double _speed = 1.0;
    private volatile bool _playing;
    private volatile bool _ended;

    /// <summary>作成する。</summary>
    public StemMixPlayer(IAudioOutput output, Func<string, IAudioDecoder> openDecoder)
    {
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _openDecoder = openDecoder ?? throw new ArgumentNullException(nameof(openDecoder));
    }

    /// <summary>最後まで再生した（音声スレッドから呼ばれる）。</summary>
    public event EventHandler? PlaybackEnded;

    /// <summary>読み込んでいるか</summary>
    public bool IsLoaded => _decoders.Length > 0;

    /// <summary>再生中か</summary>
    public bool IsPlaying => _playing;

    /// <summary>最後まで再生し終えたか（再生・シークで解除）</summary>
    public bool HasEnded => _ended;

    /// <summary>読み込んでいるパートの数</summary>
    public int Count => _decoders.Length;

    /// <summary>長さ（いちばん長いパート）</summary>
    public TimeSpan Duration { get; private set; }

    /// <summary>再生位置</summary>
    public TimeSpan Position
    {
        get
        {
            lock (_sync)
            {
                return _decoders.Length == 0 ? TimeSpan.Zero : _decoders[0].CurrentTime;
            }
        }

        set
        {
            lock (_sync)
            {
                if (_decoders.Length == 0)
                {
                    return;
                }

                TimeSpan clamped = value < TimeSpan.Zero ? TimeSpan.Zero : value > Duration ? Duration : value;
                foreach (IAudioDecoder decoder in _decoders)
                {
                    decoder.CurrentTime = clamped < decoder.TotalTime ? clamped : decoder.TotalTime;
                }

                _speedPitch!.Reset();   // 前の位置の音を捨てる（読み込んでいれば必ずある）
                _ended = false;
            }
        }
    }

    /// <summary>
    /// パートのファイルを読み込む（前のものは閉じる）。形式（周波数・チャンネル数）がそろっていなければ InvalidDataException。
    /// </summary>
    public void Load(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count == 0)
        {
            throw new ArgumentException("パートがありません。", nameof(paths));
        }

        Unload();
        var decoders = new List<IAudioDecoder>();
        try
        {
            foreach (string path in paths)
            {
                decoders.Add(_openDecoder(path));
            }

            WaveFormat first = decoders[0].WaveFormat;
            if (decoders.Any(d => d.WaveFormat.SampleRate != first.SampleRate || d.WaveFormat.Channels != first.Channels))
            {
                throw new InvalidDataException("パートのファイルの形式（サンプリング周波数・チャンネル数）がそろっていません。");
            }

            var speedPitch = new SpeedPitchSampleProvider(new MixProvider(this, WaveFormat.CreateIeeeFloatWaveFormat(first.SampleRate, first.Channels)))
            {
                Semitones = _semitones,
                Speed = _speed,
            };
            lock (_sync)
            {
                _speedPitch = speedPitch;
                _decoders = decoders.ToArray();
                _gains = Enumerable.Repeat(1f, decoders.Count).ToArray();
                Duration = decoders.Max(d => d.TotalTime);
                _ended = false;
            }

            _registration = _output.AddSource(speedPitch, SourceName);
        }
        catch
        {
            lock (_sync)
            {
                _speedPitch = null;
                _decoders = Array.Empty<IAudioDecoder>();
                _gains = Array.Empty<float>();
                Duration = TimeSpan.Zero;
            }

            decoders.ForEach(d => d.Dispose());
            throw;
        }
    }

    /// <summary>閉じる。</summary>
    public void Unload()
    {
        _playing = false;
        _registration?.Dispose();
        _registration = null;
        lock (_sync)
        {
            _speedPitch = null;
            foreach (IAudioDecoder decoder in _decoders)
            {
                decoder.Dispose();
            }

            _decoders = Array.Empty<IAudioDecoder>();
            _gains = Array.Empty<float>();
            Duration = TimeSpan.Zero;
            _ended = false;
        }
    }

    /// <summary>キー（半音、±12 に丸める）。読み込み直しても引き継ぐ。</summary>
    public int Semitones
    {
        get => _semitones;
        set
        {
            _semitones = Math.Clamp(value, SpeedPitchSampleProvider.MinSemitones, SpeedPitchSampleProvider.MaxSemitones);
            if (_speedPitch is { } speedPitch)
            {
                speedPitch.Semitones = _semitones;
            }
        }
    }

    /// <summary>再生速度（倍、0.5～2.0 に丸める）。読み込み直しても引き継ぐ。</summary>
    public double Speed
    {
        get => _speed;
        set
        {
            _speed = Math.Clamp(value, SpeedPitchSampleProvider.MinSpeed, SpeedPitchSampleProvider.MaxSpeed);
            if (_speedPitch is { } speedPitch)
            {
                speedPitch.Speed = _speed;
            }
        }
    }

    /// <summary>速度・キーの処理（確認用。読み込んでいなければ null）</summary>
    internal SpeedPitchSampleProvider? SpeedPitch => _speedPitch;

    /// <summary>パートの音量を設定する（0～1。ミュート・ソロを反映した値を渡す）。</summary>
    public void SetGain(int index, float gain)
    {
        lock (_sync)
        {
            if (index < 0 || index >= _gains.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            _gains[index] = Math.Clamp(gain, 0f, 1f);
        }
    }

    /// <summary>パートの音量（確認用）</summary>
    public float GetGain(int index)
    {
        lock (_sync)
        {
            return _gains[index];
        }
    }

    /// <summary>再生する（最後まで再生し終えていれば先頭から）。</summary>
    public void Play()
    {
        if (!IsLoaded)
        {
            return;
        }

        if (_ended)
        {
            Position = TimeSpan.Zero;
        }

        _playing = true;
    }

    /// <summary>一時停止する。</summary>
    public void Pause() => _playing = false;

    /// <summary>停止して先頭へ戻す。</summary>
    public void Stop()
    {
        _playing = false;
        Position = TimeSpan.Zero;
    }

    /// <inheritdoc />
    public void Dispose() => Unload();

    /// <summary>音声スレッドから呼ばれる読み出し。必ずバッファ全体を埋めて返す。</summary>
    private int Read(Span<float> buffer)
    {
        buffer.Clear();
        if (!_playing)
        {
            return buffer.Length;
        }

        int longest = 0;
        lock (_sync)
        {
            if (_temp.Length < buffer.Length)
            {
                _temp = new float[buffer.Length];
            }

            for (int d = 0; d < _decoders.Length; d++)
            {
                int read = _decoders[d].Read(_temp.AsSpan(0, buffer.Length));
                float gain = _gains[d];
                for (int i = 0; i < read; i++)
                {
                    buffer[i] += _temp[i] * gain;
                }

                longest = Math.Max(longest, read);
            }
        }

        if (longest == 0)
        {
            _playing = false;
            _ended = true;
            PlaybackEnded?.Invoke(this, EventArgs.Empty);
        }

        return buffer.Length;
    }

    /// <summary>共通ミキサーに渡す段。</summary>
    private sealed class MixProvider(StemMixPlayer owner, WaveFormat format) : ISampleProvider
    {
        public WaveFormat WaveFormat => format;

        public int Read(Span<float> buffer) => owner.Read(buffer);
    }
}
