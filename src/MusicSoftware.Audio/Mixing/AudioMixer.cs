using MusicSoftware.Audio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace MusicSoftware.Audio.Mixing;

/// <summary>
/// 共通ミキサーの本体（デバイスに依存しない部分）。
/// 追加された音を 48kHz・ステレオに変換して足し合わせ、全体音量をかけ、
/// 0dB を超えそうな音を音割れ防止（<see cref="PeakLimiter"/>）で下げて出力する（Issue #246）。
/// 出力デバイス側（WASAPI）はこのミキサーを ISampleProvider として読む。
/// </summary>
public sealed class AudioMixer : ISampleProvider
{
    /// <summary>内部のサンプリング周波数</summary>
    public const int SampleRate = 48000;

    /// <summary>内部のチャンネル数</summary>
    public const int Channels = 2;

    private readonly MixingSampleProvider _mixer;
    private readonly Dictionary<MixerHandle, ISampleProvider> _inputs = new();
    private readonly object _lock = new();
    private readonly PeakLimiter _limiter = new(SampleRate, Channels);
    private float _masterVolume = 1f;

    /// <summary>作成する。</summary>
    public AudioMixer()
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, Channels);

        // 入力がなくても無音を出し続ける（デバイスが止まらないように）
        _mixer = new MixingSampleProvider(WaveFormat) { ReadFully = true };
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <summary>全体の音量（0～1）</summary>
    public float MasterVolume
    {
        get => _masterVolume;
        set => _masterVolume = Math.Clamp(value, 0f, 1f);
    }

    /// <summary>
    /// 音割れ防止（出口のリミッター）を働かせるか（初期値 true、設定「音割れを防ぐ」）。
    /// false にすると、0dB を超えた音は出力側（OS・デバイス）で頭が切れて割れる。
    /// </summary>
    public bool LimiterEnabled
    {
        get => _limiter.Enabled;
        set => _limiter.Enabled = value;
    }

    /// <summary>今つながっている音の名前（確認用）</summary>
    public IReadOnlyList<string> SourceNames
    {
        get
        {
            lock (_lock)
            {
                return _inputs.Keys.Select(h => h.Name).ToList();
            }
        }
    }

    /// <summary>
    /// 音を追加する。形式が違う場合は自動で変換する。
    /// </summary>
    /// <exception cref="ArgumentException">3チャンネル以上、または浮動小数点以外の形式</exception>
    public IDisposable AddSource(ISampleProvider source, string name)
    {
        ArgumentNullException.ThrowIfNull(source);
        ISampleProvider adapted = Adapt(source);
        var handle = new MixerHandle(this, name ?? string.Empty);
        lock (_lock)
        {
            _inputs[handle] = adapted;
        }

        _mixer.AddMixerInput(adapted);
        return handle;
    }

    /// <summary>音声処理の負荷と音切れの目安（<see cref="Read"/> にかかった時間を数える）</summary>
    public AudioLoadMeter Load { get; } = new();

    /// <summary>今の時刻（刻み。テストで差し替える）</summary>
    internal Func<long> Timestamp { get; set; } = System.Diagnostics.Stopwatch.GetTimestamp;

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        long start = Timestamp();
        int read = ReadCore(buffer);
        Load.Record(Timestamp() - start, read / Channels, SampleRate);
        return read;
    }

    private int ReadCore(Span<float> buffer)
    {
        int read = _mixer.Read(buffer);
        float volume = _masterVolume;
        if (volume < 1f)
        {
            for (int i = 0; i < read; i++)
            {
                buffer[i] *= volume;
            }
        }

        _limiter.Process(buffer[..read]);
        return read;
    }

    /// <summary>
    /// 入力の形式をミキサーの形式に合わせる。
    /// </summary>
    internal static ISampleProvider Adapt(ISampleProvider source)
    {
        WaveFormat format = source.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.IeeeFloat)
        {
            throw new ArgumentException("浮動小数点（IEEE float）の音だけ追加できます。", nameof(source));
        }

        if (format.Channels < 1 || format.Channels > 2)
        {
            throw new ArgumentException("モノラルかステレオの音だけ追加できます。", nameof(source));
        }

        ISampleProvider result = source;
        if (format.SampleRate != SampleRate)
        {
            // NAudio の WdlResamplingSampleProvider は高音が削れてこもるため使わない（Issue #129）
            result = new HighQualityResampler(result, SampleRate);
        }

        if (format.Channels == 1)
        {
            result = new MonoToStereoSampleProvider(result);
        }

        return result;
    }

    private void Remove(MixerHandle handle)
    {
        ISampleProvider? input;
        lock (_lock)
        {
            if (!_inputs.Remove(handle, out input))
            {
                return;
            }
        }

        _mixer.RemoveMixerInput(input);
    }

    /// <summary>AddSource の戻り値。Dispose するとミキサーから外れる（何度呼んでもよい）。</summary>
    private sealed class MixerHandle : IDisposable
    {
        private readonly AudioMixer _owner;

        public MixerHandle(AudioMixer owner, string name)
        {
            _owner = owner;
            Name = name;
        }

        public string Name { get; }

        public void Dispose() => _owner.Remove(this);
    }
}
