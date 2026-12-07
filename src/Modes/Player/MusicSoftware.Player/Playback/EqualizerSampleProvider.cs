using MusicSoftware.Audio.Dsp;
using NAudio.Wave;

namespace MusicSoftware.Player.Playback;

/// <summary>
/// 10バンドのグラフィックイコライザー（ピーキングフィルター、Q=1.0、±12dB）。
/// ゲインの変更（UI スレッド）は記録だけ行い、係数の再計算は次の Read の先頭でまとめて行う。
/// ゲイン 0 のバンドとナイキスト周波数以上のバンドは処理しない。
/// </summary>
public sealed class EqualizerSampleProvider : ISampleProvider
{
    /// <summary>バンドの数</summary>
    public const int BandCount = 10;

    /// <summary>ゲインの上限（dB）。下限はこの符号を反転した値。</summary>
    public const float MaxGainDb = 12f;

    /// <summary>Q値</summary>
    public const double Q = 1.0;

    private readonly ISampleProvider _source;
    private readonly BiQuadFilter[,] _filters;
    private readonly float[] _gains = new float[BandCount];
    private readonly bool[] _active = new bool[BandCount];
    private readonly object _lock = new();
    private bool _dirty = true;

    /// <summary>作成する。</summary>
    public EqualizerSampleProvider(ISampleProvider source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        int channels = source.WaveFormat.Channels;
        _filters = new BiQuadFilter[BandCount, channels];
        for (int band = 0; band < BandCount; band++)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                // 周波数はナイキストを超えても BiQuadFilter 側で丸められる
                _filters[band, ch] = new BiQuadFilter(BiQuadType.Peaking, source.WaveFormat.SampleRate, Frequencies[band], Q);
            }
        }
    }

    /// <summary>各バンドの中心周波数（Hz）</summary>
    public static IReadOnlyList<double> Frequencies { get; } = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];

    /// <inheritdoc />
    public WaveFormat WaveFormat => _source.WaveFormat;

    /// <summary>イコライザーを使うか（false なら素通し）</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>バンドのゲイン（dB）を取得する。</summary>
    public float GetGain(int band)
    {
        CheckBand(band);
        lock (_lock)
        {
            return _gains[band];
        }
    }

    /// <summary>バンドのゲイン（dB）を設定する。±12dB に丸める。</summary>
    public void SetGain(int band, float gainDb)
    {
        CheckBand(band);
        lock (_lock)
        {
            _gains[band] = Math.Clamp(gainDb, -MaxGainDb, MaxGainDb);
            _dirty = true;
        }
    }

    /// <summary>処理しているバンドか（確認用。係数の再計算後の値）</summary>
    internal bool IsBandActive(int band) => _active[band];

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int read = _source.Read(buffer);
        UpdateCoefficientsIfNeeded();
        if (!Enabled)
        {
            return read;
        }

        int channels = WaveFormat.Channels;
        for (int i = 0; i < read; i++)
        {
            int ch = i % channels;
            float value = buffer[i];
            for (int band = 0; band < BandCount; band++)
            {
                if (_active[band])
                {
                    value = _filters[band, ch].Transform(value);
                }
            }

            buffer[i] = value;
        }

        return read;
    }

    private static void CheckBand(int band)
    {
        if (band < 0 || band >= BandCount)
        {
            throw new ArgumentOutOfRangeException(nameof(band));
        }
    }

    private void UpdateCoefficientsIfNeeded()
    {
        lock (_lock)
        {
            if (!_dirty)
            {
                return;
            }

            int sampleRate = WaveFormat.SampleRate;
            double nyquist = sampleRate / 2.0;
            for (int band = 0; band < BandCount; band++)
            {
                bool active = _gains[band] != 0 && Frequencies[band] < nyquist;
                for (int ch = 0; ch < _filters.GetLength(1); ch++)
                {
                    if (active && !_active[band])
                    {
                        // 使っていなかったバンドは古い状態が残っているので消してから使う
                        _filters[band, ch].Reset();
                    }

                    if (active)
                    {
                        _filters[band, ch].Configure(BiQuadType.Peaking, sampleRate, Frequencies[band], Q, _gains[band]);
                    }
                }

                _active[band] = active;
            }

            _dirty = false;
        }
    }
}
