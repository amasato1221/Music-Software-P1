using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Engine;

/// <summary>
/// テンポ・拍子と時間の換算（ティック⇔秒⇔サンプル数）。
/// テンポ・拍子の変化点（Issue #164）を含めた換算（<see cref="TempoMap"/>・<see cref="BarTimeline"/>）を持ち、
/// 音声スレッドからも読むため、換算は作り直して参照ごと入れ替える。
/// 秒・サンプル数は曲の頭（ティック 0）からの位置として数える。
/// </summary>
public sealed class TransportClock
{
    private TempoMap _tempoMap = new(120);
    private BarTimeline _timeline = new(4, 4);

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

    /// <summary>テンポの変化点を含めた換算</summary>
    public TempoMap TempoMap => Volatile.Read(ref _tempoMap);

    /// <summary>拍子の変化点を含めた小節の換算</summary>
    public BarTimeline Timeline => Volatile.Read(ref _timeline);

    /// <summary>
    /// 曲の最初のテンポ（20～300 BPM に丸める）。設定すると途中の変化点はなくなる（テスト・単純な曲用。曲は <see cref="Apply"/> で取り込む）。
    /// </summary>
    public double Tempo
    {
        get => TempoMap.InitialTempo;
        set => Volatile.Write(ref _tempoMap, new TempoMap(value));
    }

    /// <summary>曲の最初の拍子の分子（1～32）。設定すると途中の変化点はなくなる</summary>
    public int Numerator
    {
        get => Timeline.MeterAt(0).Numerator;
        set => Volatile.Write(ref _timeline, new BarTimeline(value, Denominator));
    }

    /// <summary>曲の最初の拍子の分母（2,4,8,16 以外は 4）。設定すると途中の変化点はなくなる</summary>
    public int Denominator
    {
        get => Timeline.MeterAt(0).Denominator;
        set => Volatile.Write(ref _timeline, new BarTimeline(Numerator, value));
    }

    /// <summary>曲の最初の 1 拍のティック数</summary>
    public long TicksPerBeat => Timeline.BeatTicksAt(0);

    /// <summary>曲の最初の 1 小節のティック数</summary>
    public long TicksPerBar => Timeline.TicksPerBar;

    /// <summary>曲の最初のテンポで 1 サンプルに進むティック数（途中の位置は <see cref="TicksPerSampleAt"/>）</summary>
    public double TicksPerSample => TicksPerSampleAt(0);

    /// <summary>プロジェクトのテンポ・拍子と変化点を取り込む。</summary>
    public void Apply(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        Volatile.Write(ref _tempoMap, TempoMap.For(project));
        Volatile.Write(ref _timeline, BarTimeline.For(project));
    }

    /// <summary>その位置のテンポで 1 サンプルに進むティック数。</summary>
    public double TicksPerSampleAt(double tick) => TempoMap.TicksPerSecondAt(tick) / SampleRate;

    /// <summary>ティック（曲の頭から）→ 秒（曲の頭から）</summary>
    public double TicksToSeconds(double ticks) => TempoMap.SecondsAt(ticks);

    /// <summary>秒（曲の頭から）→ ティック（曲の頭から）</summary>
    public double SecondsToTicks(double seconds) => TempoMap.TickAt(seconds);

    /// <summary>ティック → サンプル数（曲の頭から、四捨五入）</summary>
    public long TicksToSamples(double ticks) => (long)Math.Round(TicksToSeconds(ticks) * SampleRate);

    /// <summary>サンプル数 → ティック（曲の頭から）</summary>
    public double SamplesToTicks(long samples) => SecondsToTicks((double)samples / SampleRate);

    /// <summary>
    /// 再生位置を「小節:拍:ティック」（小節と拍は1から）で表す。カウントイン中（負の値）は小節が0以下になる。
    /// </summary>
    public string FormatPosition(long tick) => Timeline.FormatPosition(tick);

    /// <summary>負の数でも切り捨てになる割り算。</summary>
    internal static long FloorDiv(long a, long b) => BarTimeline.FloorDiv(a, b);
}
