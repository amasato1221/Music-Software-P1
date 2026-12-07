using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Dsp;
using NAudio.Wave;

namespace MusicSoftware.Player.Playback;

/// <summary>
/// 再生エンジン。音の流れ：
/// デコーダー → （3ch 以上ならステレオへ）→ キー・速度 → イコライザー → SampleTap（スペクトラム用）→ 再生制御（一時停止＝無音・終端検出・音量）→ 共通ミキサー。
/// 一時停止中も共通ミキサーからは外さない（無音を返す）。
/// </summary>
public sealed class PlaybackEngine : IPlaybackEngine
{
    /// <summary>スペクトラム用に取り出すサンプル数</summary>
    public const int SpectrumBlockSize = 2048;

    /// <summary>共通ミキサーに表示する名前</summary>
    public const string SourceName = "プレイヤー";

    private readonly IAudioOutput _output;
    private readonly Func<string, IAudioDecoder> _openDecoder;
    private readonly object _sync = new();
    private readonly float[] _gains = new float[EqualizerSampleProvider.BandCount];
    private IAudioDecoder? _decoder;
    private EqualizerSampleProvider? _equalizer;
    private SpeedPitchSampleProvider? _speedPitch;
    private int _semitones;
    private double _speed = 1.0;
    private SampleTap? _tap;
    private IDisposable? _registration;
    private volatile bool _playing;
    private volatile bool _ended;
    private volatile float _volume = 1f;
    private bool _equalizerEnabled = true;

    /// <summary>作成する。</summary>
    /// <param name="output">共通ミキサー</param>
    /// <param name="openDecoder">ファイルを開くデコーダーを作る処理（開けなければ例外）</param>
    public PlaybackEngine(IAudioOutput output, Func<string, IAudioDecoder> openDecoder)
    {
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _openDecoder = openDecoder ?? throw new ArgumentNullException(nameof(openDecoder));
    }

    /// <inheritdoc />
    public event EventHandler? PlaybackEnded;

    /// <inheritdoc />
    public event EventHandler<float[]>? SpectrumSamples;

    /// <inheritdoc />
    public bool IsLoaded => _decoder is not null;

    /// <inheritdoc />
    public bool IsPlaying => _playing;

    /// <inheritdoc />
    public bool HasEnded => _ended;

    /// <inheritdoc />
    public TimeSpan Position
    {
        get => _decoder?.CurrentTime ?? TimeSpan.Zero;
        set
        {
            if (_decoder is null)
            {
                return;
            }

            TimeSpan clamped = value < TimeSpan.Zero ? TimeSpan.Zero : value > Duration ? Duration : value;
            lock (_sync)
            {
                _decoder.CurrentTime = clamped;
                _speedPitch!.Reset();   // 読み込み中は必ずある
                _ended = false;
            }
        }
    }

    /// <inheritdoc />
    public TimeSpan Duration => _decoder?.TotalTime ?? TimeSpan.Zero;

    /// <inheritdoc />
    public int SampleRate => _decoder?.WaveFormat.SampleRate ?? 0;

    /// <inheritdoc />
    public float Volume
    {
        get => _volume;
        set => _volume = Math.Clamp(value, 0f, 1f);
    }

    /// <inheritdoc />
    public bool EqualizerEnabled
    {
        get => _equalizerEnabled;
        set
        {
            _equalizerEnabled = value;
            if (_equalizer is not null)
            {
                _equalizer.Enabled = value;
            }
        }
    }

    /// <inheritdoc />
    public int PitchSemitones
    {
        get => _semitones;
        set
        {
            _semitones = Math.Clamp(value, SpeedPitchSampleProvider.MinSemitones, SpeedPitchSampleProvider.MaxSemitones);
            if (_speedPitch is not null)
            {
                _speedPitch.Semitones = _semitones;
            }
        }
    }

    /// <inheritdoc />
    public double Speed
    {
        get => _speed;
        set
        {
            _speed = Math.Clamp(value, SpeedPitchSampleProvider.MinSpeed, SpeedPitchSampleProvider.MaxSpeed);
            if (_speedPitch is not null)
            {
                _speedPitch.Speed = _speed;
            }
        }
    }

    /// <inheritdoc />
    public void Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Unload();

        IAudioDecoder decoder = _openDecoder(path);
        try
        {
            ISampleProvider source = decoder.WaveFormat.Channels > 2 ? new FirstTwoChannels(decoder) : decoder;
            var speedPitch = new SpeedPitchSampleProvider(source) { Semitones = _semitones, Speed = _speed };
            var equalizer = new EqualizerSampleProvider(speedPitch) { Enabled = _equalizerEnabled };
            for (int band = 0; band < _gains.Length; band++)
            {
                equalizer.SetGain(band, _gains[band]);
            }

            var tap = new SampleTap(equalizer, SpectrumBlockSize);
            tap.BlockReady += OnBlockReady;
            var control = new PlaybackControl(this, tap, decoder);
            _registration = _output.AddSource(control, SourceName);
            _decoder = decoder;
            _equalizer = equalizer;
            _speedPitch = speedPitch;
            _tap = tap;
            _ended = false;
        }
        catch
        {
            decoder.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public void Unload()
    {
        _playing = false;
        _registration?.Dispose();
        _registration = null;
        if (_tap is not null)
        {
            _tap.BlockReady -= OnBlockReady;
            _tap = null;
        }

        lock (_sync)
        {
            _decoder?.Dispose();
            _decoder = null;
            _equalizer = null;
            _speedPitch = null;
        }

        _ended = false;
    }

    /// <inheritdoc />
    public void Play()
    {
        if (_decoder is null)
        {
            return;
        }

        _ended = false;
        _playing = true;
    }

    /// <inheritdoc />
    public void Pause() => _playing = false;

    /// <inheritdoc />
    public void Stop()
    {
        _playing = false;
        Position = TimeSpan.Zero;
    }

    /// <inheritdoc />
    public void SetEqualizerGain(int band, float gainDb)
    {
        if (band < 0 || band >= _gains.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(band));
        }

        _gains[band] = gainDb;
        _equalizer?.SetGain(band, gainDb);
    }

    /// <inheritdoc />
    public void Dispose() => Unload();

    /// <summary>今のイコライザー（確認用）</summary>
    internal EqualizerSampleProvider? Equalizer => _equalizer;

    /// <summary>今のキー・速度の処理（確認用）</summary>
    internal SpeedPitchSampleProvider? SpeedPitch => _speedPitch;

    private void OnBlockReady(object? sender, float[] samples) => SpectrumSamples?.Invoke(this, samples);

    /// <summary>
    /// 音声スレッドから呼ばれる読み出し。必ずバッファ全体を埋めて返す（共通ミキサーから外されないように）。
    /// </summary>
    private int ReadFromChain(ISampleProvider chain, IAudioDecoder decoder, Span<float> buffer)
    {
        if (!_playing)
        {
            buffer.Clear();
            return buffer.Length;
        }

        int read;
        lock (_sync)
        {
            if (!ReferenceEquals(_decoder, decoder))
            {
                // 前に読み込んだ曲の段がまだミキサーに残っている場合は無音にする（閉じたデコーダーを読まない）
                buffer.Clear();
                return buffer.Length;
            }

            read = chain.Read(buffer);
        }

        buffer[read..].Clear();
        float volume = _volume;
        for (int i = 0; i < read; i++)
        {
            buffer[i] *= volume;
        }

        if (read == 0)
        {
            _playing = false;
            _ended = true;
            PlaybackEnded?.Invoke(this, EventArgs.Empty);
        }

        return buffer.Length;
    }

    /// <summary>共通ミキサーに渡す最後の段。</summary>
    private sealed class PlaybackControl(PlaybackEngine owner, ISampleProvider chain, IAudioDecoder decoder) : ISampleProvider
    {
        public WaveFormat WaveFormat => chain.WaveFormat;

        public int Read(Span<float> buffer) => owner.ReadFromChain(chain, decoder, buffer);
    }

    /// <summary>3チャンネル以上の音から最初の2チャンネル（左・右）だけを取り出す。</summary>
    internal sealed class FirstTwoChannels : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly int _channels;
        private float[] _buffer = Array.Empty<float>();

        public FirstTwoChannels(ISampleProvider source)
        {
            _source = source;
            _channels = source.WaveFormat.Channels;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
        }

        public WaveFormat WaveFormat { get; }

        public int Read(Span<float> buffer)
        {
            int frames = buffer.Length / 2;
            int needed = frames * _channels;
            if (_buffer.Length < needed)
            {
                _buffer = new float[needed];
            }

            int read = _source.Read(_buffer.AsSpan(0, needed));
            int readFrames = read / _channels;
            for (int f = 0; f < readFrames; f++)
            {
                buffer[f * 2] = _buffer[f * _channels];
                buffer[f * 2 + 1] = _buffer[f * _channels + 1];
            }

            return readFrames * 2;
        }
    }
}
