using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Engine;

/// <summary>
/// テンポ・拍子と時間の換算（ティック⇔秒⇔サンプル数）。
/// 秒 = ティック ÷ 480 × 60 ÷ テンポ。
/// テンポは音声スレッドからも読むため volatile で持つ。
/// </summary>
public sealed class TransportClock
{
    private volatile int _numerator = 4;
    private volatile int _denominator = 4;
    private double _tempo = 120;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    public TransportClock(int sampleRate = 48000)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        SampleRate = sampleRate;
    }

    /// <summary>4分音符あたりのティック数</summary>
    public int Ppq => SequencerProject.Ppq;

    /// <summary>サンプリング周波数</summary>
    public int SampleRate { get; }

    /// <summary>テンポ（20～300 BPM に丸める）</summary>
    public double Tempo
    {
        get => Volatile.Read(ref _tempo);
        set => Volatile.Write(ref _tempo, SequencerProject.ClampTempo(value));
    }

    /// <summary>拍子の分子（1～32）</summary>
    public int Numerator
    {
        get => _numerator;
        set => _numerator = Math.Clamp(value, 1, 32);
    }

    /// <summary>拍子の分母（2,4,8,16 以外は 4）</summary>
    public int Denominator
    {
        get => _denominator;
        set => _denominator = SequencerProject.IsValidDenominator(value) ? value : 4;
    }

    /// <summary>1拍のティック数</summary>
    public long TicksPerBeat => (long)Ppq * 4 / Denominator;

    /// <summary>1小節のティック数</summary>
    public long TicksPerBar => TicksPerBeat * Numerator;

    /// <summary>1サンプルで進むティック数</summary>
    public double TicksPerSample => Tempo * Ppq / (60.0 * SampleRate);

    /// <summary>プロジェクトのテンポと拍子を取り込む。</summary>
    public void Apply(SequencerProject project)
    {
        Tempo = project.Tempo;
        Numerator = project.Numerator;
        Denominator = project.Denominator;
    }

    /// <summary>ティック → 秒</summary>
    public double TicksToSeconds(double ticks) => ticks / Ppq * 60.0 / Tempo;

    /// <summary>秒 → ティック</summary>
    public double SecondsToTicks(double seconds) => seconds * Tempo / 60.0 * Ppq;

    /// <summary>ティック → サンプル数（四捨五入）</summary>
    public long TicksToSamples(double ticks) => (long)Math.Round(TicksToSeconds(ticks) * SampleRate);

    /// <summary>サンプル数 → ティック</summary>
    public double SamplesToTicks(long samples) => SecondsToTicks((double)samples / SampleRate);

    /// <summary>
    /// 再生位置を「小節:拍:ティック」（小節と拍は1から）で表す。カウントイン中（負の値）は小節が0以下になる。
    /// </summary>
    public string FormatPosition(long tick)
    {
        long bar = FloorDiv(tick, TicksPerBar);
        long inBar = tick - (bar * TicksPerBar);
        long beat = inBar / TicksPerBeat;
        long sub = inBar - (beat * TicksPerBeat);
        return $"{bar + 1}:{beat + 1}:{sub:000}";
    }

    /// <summary>負の数でも切り捨てになる割り算。</summary>
    internal static long FloorDiv(long a, long b)
    {
        long q = a / b;
        return (a % b != 0) && ((a < 0) != (b < 0)) ? q - 1 : q;
    }
}
