using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace MusicSoftware.Player.Playback;

/// <summary>ピッチ・速度の処理の通り道</summary>
public enum SpeedPitchPath
{
    /// <summary>何もしない（標準）</summary>
    Bypass,

    /// <summary>再サンプリングだけ（速度と高さの変化がちょうど打ち消し合う場合）</summary>
    RateOnly,

    /// <summary>再サンプリング＋ピッチシフター</summary>
    Shift,
}

/// <summary>
/// キー（半音、±12）と再生速度（0.5～2.0倍）を別々に変える。
/// 速度は RateSampleProvider で変え、それで変わった高さと、指定のキーの変化をまとめて
/// NAudio の SmbPitchShiftingSampleProvider で補正する。標準のときは元の音をそのまま通す。
/// 設定は UI スレッド、読み出しは音声スレッドから行われる。
/// </summary>
public sealed class SpeedPitchSampleProvider : ISampleProvider
{
    /// <summary>キーの下限（半音）</summary>
    public const int MinSemitones = -12;

    /// <summary>キーの上限（半音）</summary>
    public const int MaxSemitones = 12;

    /// <summary>速度の下限</summary>
    public const double MinSpeed = 0.5;

    /// <summary>速度の上限</summary>
    public const double MaxSpeed = 2.0;

    private readonly ISampleProvider _source;
    private readonly RateSampleProvider _rate;
    private readonly SmbPitchShiftingSampleProvider _shifter;
    private volatile int _semitones;
    private double _speed = 1.0;
    private SpeedPitchPath _lastPath = SpeedPitchPath.Bypass;

    /// <summary>作成する。</summary>
    public SpeedPitchSampleProvider(ISampleProvider source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _rate = new RateSampleProvider(source);
        _shifter = new SmbPitchShiftingSampleProvider(_rate);
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat => _source.WaveFormat;

    /// <summary>キー（半音）。±12 に丸める。</summary>
    public int Semitones
    {
        get => _semitones;
        set => _semitones = Math.Clamp(value, MinSemitones, MaxSemitones);
    }

    /// <summary>再生速度（倍）。0.5～2.0 に丸める。</summary>
    public double Speed
    {
        get => Volatile.Read(ref _speed);
        set => Volatile.Write(ref _speed, Math.Clamp(value, MinSpeed, MaxSpeed));
    }

    /// <summary>ピッチシフターにかける倍率（キーの倍率 ÷ 速度）。</summary>
    public static double PitchFactor(int semitones, double speed) => Math.Pow(2, semitones / 12.0) / speed;

    /// <summary>設定から通り道を決める。</summary>
    public static SpeedPitchPath ChoosePath(int semitones, double speed)
    {
        if (semitones == 0 && speed == 1.0)
        {
            return SpeedPitchPath.Bypass;
        }

        return Math.Abs(PitchFactor(semitones, speed) - 1.0) < 1e-6 ? SpeedPitchPath.RateOnly : SpeedPitchPath.Shift;
    }

    /// <summary>最後に使った通り道（確認用）</summary>
    internal SpeedPitchPath LastPath => _lastPath;

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int semitones = Semitones;
        double speed = Speed;
        SpeedPitchPath path = ChoosePath(semitones, speed);
        if (path != _lastPath)
        {
            // 通り道が変わったら、ためていた古いサンプルを捨てる
            _rate.Reset();
            _lastPath = path;
        }

        switch (path)
        {
            case SpeedPitchPath.Bypass:
                return _source.Read(buffer);
            case SpeedPitchPath.RateOnly:
                _rate.Rate = speed;
                return _rate.Read(buffer);
            default:
                _rate.Rate = speed;
                _shifter.PitchFactor = (float)PitchFactor(semitones, speed);
                return _shifter.Read(buffer);
        }
    }

    /// <summary>シークしたときに呼ぶ（前の位置のサンプルを捨てる）。</summary>
    public void Reset() => _rate.Reset();
}
