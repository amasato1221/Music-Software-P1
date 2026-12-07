namespace MusicSoftware.Synth.Engine;

/// <summary>
/// ADSR エンベロープ（直線）。値は 0～1。
/// 時間はいずれも「0 から 1（または 1 から 0）まで変わる時間」として扱う。
/// </summary>
internal sealed class AdsrEnvelope
{
    /// <summary>時間の最小値（秒）。0 秒にするとプツッという音が出るため</summary>
    public const double MinSeconds = 0.001;

    private double _attackStep = 1;
    private double _decayStep = 1;
    private double _releaseStep = 1;
    private double _sustain = 1;
    private double _level;

    /// <summary>現在の段階</summary>
    public EnvelopeStage Stage { get; private set; } = EnvelopeStage.Idle;

    /// <summary>現在の値（0～1）</summary>
    public float Level => (float)_level;

    /// <summary>動作中（停止以外）かどうか</summary>
    public bool IsActive => Stage != EnvelopeStage.Idle;

    /// <summary>時間と持続レベルを設定する。</summary>
    /// <param name="attack">アタック（秒）</param>
    /// <param name="decay">ディケイ（秒）</param>
    /// <param name="sustain">サステイン（0～1）</param>
    /// <param name="release">リリース（秒）</param>
    /// <param name="sampleRate">サンプリング周波数 (Hz)</param>
    public void Configure(double attack, double decay, double sustain, double release, int sampleRate)
    {
        _attackStep = Step(attack, sampleRate);
        _decayStep = Step(decay, sampleRate);
        _releaseStep = Step(release, sampleRate);
        _sustain = Math.Clamp(sustain, 0, 1);
    }

    /// <summary>鳴らし始める（現在の値から立ち上がる。途中から再開しても音が途切れない）。</summary>
    public void Start() => Stage = EnvelopeStage.Attack;

    /// <summary>鍵盤を離した（停止中なら何もしない）。</summary>
    public void Release()
    {
        if (Stage != EnvelopeStage.Idle)
        {
            Stage = EnvelopeStage.Release;
        }
    }

    /// <summary>すぐに止める。</summary>
    public void Reset()
    {
        Stage = EnvelopeStage.Idle;
        _level = 0;
    }

    /// <summary>1サンプル進めて値を返す。</summary>
    public float Next()
    {
        switch (Stage)
        {
            case EnvelopeStage.Attack:
                _level += _attackStep;
                if (_level >= 1)
                {
                    _level = 1;
                    Stage = EnvelopeStage.Decay;
                }

                break;
            case EnvelopeStage.Decay:
                _level -= _decayStep;
                if (_level <= _sustain)
                {
                    _level = _sustain;
                    Stage = EnvelopeStage.Sustain;
                }

                break;
            case EnvelopeStage.Sustain:
                _level = _sustain;
                break;
            case EnvelopeStage.Release:
                _level -= _releaseStep;
                if (_level <= 0)
                {
                    _level = 0;
                    Stage = EnvelopeStage.Idle;
                }

                break;
        }

        return (float)_level;
    }

    private static double Step(double seconds, int sampleRate) => 1.0 / (Math.Max(seconds, MinSeconds) * sampleRate);
}
