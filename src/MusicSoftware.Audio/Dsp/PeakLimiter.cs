namespace MusicSoftware.Audio.Dsp;

/// <summary>
/// 出口の音割れ防止（ピークリミッター、Issue #246）。
/// 音量の大きい曲などで 0dB（1.0）を超える音を、上限（初期値 -0.3dB）を超えないように一時的に下げる。
/// 上限より小さい音には何もしない。先読みはしないので、音の遅れは増えない。
/// 下げるときはそのサンプルから下げ（瞬時）、上限を下回ったら <see cref="ReleaseMilliseconds"/> かけて元へ戻す。
/// チャンネルは連動させる（左右で同じだけ下げて、定位を変えない）。
/// 有効・無効は UI スレッド、処理は音声スレッドから呼ばれる。
/// </summary>
public sealed class PeakLimiter
{
    /// <summary>上限の初期値（-0.3dBFS ≒ 0.966）</summary>
    public const float DefaultCeiling = 0.9660509f;

    /// <summary>元へ戻す時間の初期値（ミリ秒）</summary>
    public const double DefaultReleaseMilliseconds = 100;

    private readonly int _channels;
    private readonly float _releaseCoefficient;
    private volatile bool _enabled = true;
    private float _gain = 1f;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数（1以上）</param>
    /// <param name="channels">チャンネル数（1以上）</param>
    /// <param name="ceiling">上限（0より大きく1以下）</param>
    /// <param name="releaseMilliseconds">元へ戻す時間（ミリ秒、0より大きい）</param>
    /// <exception cref="ArgumentOutOfRangeException">範囲外の値</exception>
    public PeakLimiter(int sampleRate, int channels, float ceiling = DefaultCeiling, double releaseMilliseconds = DefaultReleaseMilliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);
        if (!(ceiling > 0f && ceiling <= 1f))
        {
            throw new ArgumentOutOfRangeException(nameof(ceiling), ceiling, "上限は 0 より大きく 1 以下にしてください。");
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(releaseMilliseconds, 0);
        _channels = channels;
        Ceiling = ceiling;
        ReleaseMilliseconds = releaseMilliseconds;

        // 1サンプルごとに「目標との差」をこの割合に縮める（約 releaseMilliseconds で差が 1/e になる）
        _releaseCoefficient = (float)Math.Exp(-1000.0 / (releaseMilliseconds * sampleRate));
    }

    /// <summary>上限（振幅）</summary>
    public float Ceiling { get; }

    /// <summary>元へ戻す時間（ミリ秒）</summary>
    public double ReleaseMilliseconds { get; }

    /// <summary>働かせるか（初期値 true）。false にすると何もしない。</summary>
    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    /// <summary>今かけている倍率（1 = 下げていない）。確認用。</summary>
    public float CurrentGain => _gain;

    /// <summary>
    /// サンプル（インターリーブ）をその場で処理する。長さはチャンネル数の倍数とする（端数は最後のフレームとして扱う）。
    /// </summary>
    public void Process(Span<float> samples)
    {
        if (!_enabled)
        {
            // 無効の間は下げた分を持ち越さない（有効に戻したときに急に小さくならないように）
            _gain = 1f;
            return;
        }

        float gain = _gain;
        float ceiling = Ceiling;
        for (int start = 0; start < samples.Length; start += _channels)
        {
            int end = Math.Min(start + _channels, samples.Length);
            float peak = 0f;
            for (int i = start; i < end; i++)
            {
                peak = Math.Max(peak, Math.Abs(samples[i]));
            }

            // このフレームを上限に収める倍率
            float target = peak > ceiling ? ceiling / peak : 1f;
            if (target < gain)
            {
                // 上限を超える分はすぐに下げる（頭が切れないように）
                gain = target;
            }
            else
            {
                // 下げる必要がなくなったら、ゆっくり目標（最大 1）へ戻す。戻す途中も目標は超えない
                gain = target + (gain - target) * _releaseCoefficient;
            }

            for (int i = start; i < end; i++)
            {
                samples[i] *= gain;
            }
        }

        _gain = gain;
    }

    /// <summary>下げている状態を元に戻す（再生の開き直しなど）。</summary>
    public void Reset() => _gain = 1f;
}
