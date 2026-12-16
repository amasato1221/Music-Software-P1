namespace MusicSoftware.Sequencer.Model;

/// <summary>
/// 曲の途中のテンポの変化点（Issue #164）。その位置から次の変化点まで、このテンポで進む（だんだん変わる形は持たない）。
/// 曲の最初のテンポは <see cref="SequencerProject.Tempo"/> に持ち、この一覧には 0 より後の位置だけを入れる。
/// </summary>
public sealed class TempoChange
{
    /// <summary>空の変化点を作る（JSON 読み込み用）。</summary>
    public TempoChange()
    {
    }

    /// <summary>値を指定して作る。</summary>
    /// <param name="tick">位置（ティック。画面からは小節の頭に置く。MIDI 読み込みでは元の位置のまま）</param>
    /// <param name="bpm">テンポ（BPM）</param>
    public TempoChange(long tick, double bpm)
    {
        Tick = tick;
        Bpm = bpm;
    }

    /// <summary>位置（ティック、1 以上）</summary>
    public long Tick { get; set; }

    /// <summary>テンポ（BPM、20～300）</summary>
    public double Bpm { get; set; } = 120;

    /// <summary>複製する。</summary>
    public TempoChange Clone() => new(Tick, Bpm);
}

/// <summary>
/// 曲の途中の拍子の変化点（Issue #164）。小節の頭にだけ置ける。
/// 曲の最初の拍子は <see cref="SequencerProject.Numerator"/>・<see cref="SequencerProject.Denominator"/> に持ち、この一覧には 2 小節目（番号 1）以降だけを入れる。
/// </summary>
public sealed class MeterChange
{
    /// <summary>空の変化点を作る（JSON 読み込み用）。</summary>
    public MeterChange()
    {
    }

    /// <summary>値を指定して作る。</summary>
    /// <param name="barIndex">小節の番号（0 始まり。画面には +1 して出す）</param>
    /// <param name="numerator">分子（1～32）</param>
    /// <param name="denominator">分母（2,4,8,16）</param>
    public MeterChange(int barIndex, int numerator, int denominator)
    {
        BarIndex = barIndex;
        Numerator = numerator;
        Denominator = denominator;
    }

    /// <summary>小節の番号（0 始まり、1 以上）</summary>
    public int BarIndex { get; set; }

    /// <summary>拍子の分子（1～32）</summary>
    public int Numerator { get; set; } = 4;

    /// <summary>拍子の分母（2,4,8,16）</summary>
    public int Denominator { get; set; } = 4;

    /// <summary>複製する。</summary>
    public MeterChange Clone() => new(BarIndex, Numerator, Denominator);
}
