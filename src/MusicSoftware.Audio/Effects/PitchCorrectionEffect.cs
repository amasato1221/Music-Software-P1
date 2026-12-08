using MusicSoftware.Audio.Dsp;
using NAudio.Dsp;

namespace MusicSoftware.Audio.Effects;

/// <summary>自動ピッチ補正で使うスケール。</summary>
public enum PitchCorrectionScale
{
    /// <summary>クロマチック（12音すべて。一番近い半音に寄せる）</summary>
    Chromatic = 0,

    /// <summary>メジャー（長調）</summary>
    Major = 1,

    /// <summary>ナチュラルマイナー（短調）</summary>
    Minor = 2,
}

/// <summary>
/// 音程（小数のノート番号）を、キーとスケールの中で一番近い音に合わせる計算。
/// </summary>
public static class ScaleQuantizer
{
    private static readonly int[] MajorSteps = { 0, 2, 4, 5, 7, 9, 11 };
    private static readonly int[] MinorSteps = { 0, 2, 3, 5, 7, 8, 10 };

    /// <summary>キーの音名（0=C ～ 11=B）</summary>
    public static IReadOnlyList<string> KeyNames { get; } = new[] { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    /// <summary>スケールの表示名（列挙の値の順）</summary>
    public static IReadOnlyList<string> ScaleNames { get; } = new[] { "クロマチック", "メジャー", "マイナー" };

    /// <summary>そのノート番号（整数）がキーとスケールに含まれるか。</summary>
    public static bool Contains(int note, int key, PitchCorrectionScale scale)
    {
        if (scale == PitchCorrectionScale.Chromatic)
        {
            return true;
        }

        int degree = ((note - key) % 12 + 12) % 12;
        int[] steps = scale == PitchCorrectionScale.Major ? MajorSteps : MinorSteps;
        return Array.IndexOf(steps, degree) >= 0;
    }

    /// <summary>
    /// 一番近いスケール内のノート番号を返す。真ん中ちょうどのときは低い方を選ぶ。
    /// </summary>
    /// <param name="note">音程（小数のノート番号、69 = A4）</param>
    /// <param name="key">キー（0=C ～ 11=B。範囲外は 12 で割った余りを使う）</param>
    /// <param name="scale">スケール</param>
    public static int Nearest(double note, int key, PitchCorrectionScale scale)
    {
        if (double.IsNaN(note) || double.IsInfinity(note))
        {
            throw new ArgumentOutOfRangeException(nameof(note), "音程が数値ではありません。");
        }

        int below = (int)Math.Floor(note);
        int above = below + 1;
        // スケール内の音は 2 半音以内に必ずあるので、上下 2 つずつ探せば足りる
        while (!Contains(below, key, scale))
        {
            below--;
        }

        while (!Contains(above, key, scale))
        {
            above++;
        }

        return note - below <= above - note ? below : above;
    }
}

/// <summary>
/// 自動ピッチ補正。入力の音程を調べ、キーとスケールの中で一番近い音へ寄せる。
/// 「速さ」が 0 ms で強さ 100% のときは、音程の揺れがなくなる機械的な効果になる。
/// 単音（歌・楽器の単音）向け。和音は音程が決まらないので補正しない（素通しに近づく）。
/// </summary>
public sealed class PitchCorrectionEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "pitchcorrection";

    /// <summary>音程を調べる長さ（サンプル数）</summary>
    public const int AnalysisWindow = 2048;

    /// <summary>音程を調べ直す間隔（サンプル数）</summary>
    public const int AnalysisHop = 1024;

    /// <summary>音程を変える処理（フェーズボコーダー）の FFT の長さ</summary>
    public const int FftSize = 2048;

    /// <summary>音程を変える処理の重ね合わせ数</summary>
    public const int Oversampling = 4;

    /// <summary>
    /// NAudio の SmbPitchShifter は窓の重ね合わせで音量が 1.5 倍になるため、元の音量に戻す倍率。
    /// </summary>
    public const float ShifterGainCompensation = 2f / 3f;

    /// <summary>補正しない最小の差（半音）。これより小さいずれは直さない。</summary>
    public const double MinCorrection = 0.001;

    /// <summary>調べる最低の周波数（Hz）</summary>
    public const double MinHz = 70;

    /// <summary>調べる最高の周波数（Hz）</summary>
    public const double MaxHz = 1000;

    private SmbPitchShifter[] _shifters = Array.Empty<SmbPitchShifter>();
    private float[] _analysis = Array.Empty<float>();
    private float[] _channelBuffer = Array.Empty<float>();
    private int _analysisFill;
    private int _sinceAnalysis;
    private double _targetShift;
    private double _currentShift;

    /// <summary>作成する。初期値：キー C、メジャー、強さ 100%、速さ 50ms。</summary>
    public PitchCorrectionEffect()
        : base(Id, "自動ピッチ補正",
            new EffectParameter { Key = "key", Name = "キー", Min = 0, Max = 11, Default = 0, Labels = ScaleQuantizer.KeyNames },
            new EffectParameter { Key = "scale", Name = "スケール", Min = 0, Max = 2, Default = 1, Labels = ScaleQuantizer.ScaleNames },
            new EffectParameter { Key = "strength", Name = "強さ", Min = 0, Max = 100, Default = 100, Unit = "%" },
            new EffectParameter { Key = "speed", Name = "寄せる速さ", Min = 0, Max = 500, Default = 50, Unit = "ms" })
    {
    }

    /// <summary>直前に調べた音程（小数のノート番号。音程が決まらなかったときは null）</summary>
    public double? DetectedNote { get; private set; }

    /// <summary>今かけている音程の変化（半音）</summary>
    public double CurrentShift => _currentShift;

    /// <summary>キー（0=C ～ 11=B）</summary>
    public int Key => (int)Math.Round(Param(0));

    /// <summary>スケール</summary>
    public PitchCorrectionScale Scale => (PitchCorrectionScale)(int)Math.Round(Param(1));

    /// <summary>音の遅れ分（窓の重なりを含めて FFT 2 つ分）を末尾に足す。</summary>
    public override double TailSeconds => SampleRate == 0 ? 0 : 2.0 * FftSize / SampleRate;

    /// <summary>
    /// 調べた音程から、寄せたい変化量（半音）を求める。音程が決まらないときは 0（元の音程）。
    /// </summary>
    public static double DesiredShift(double? detectedNote, int key, PitchCorrectionScale scale, double strength)
    {
        if (detectedNote is not double note)
        {
            return 0;
        }

        double diff = ScaleQuantizer.Nearest(note, key, scale) - note;
        return diff * Math.Clamp(strength, 0, 1);
    }

    /// <summary>
    /// 「寄せる速さ」（ms）から、1 回の調べ直しで目標へ近づく割合（0～1）を求める。0 ms はすぐに目標へ移る。
    /// </summary>
    public static double SmoothingFactor(double speedMs, int hopSamples, int sampleRate)
    {
        if (speedMs <= 0)
        {
            return 1;
        }

        double hopMs = 1000.0 * hopSamples / sampleRate;
        return 1 - Math.Exp(-hopMs / speedMs);
    }

    /// <inheritdoc />
    public override void Reset()
    {
        OnPrepare();
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        _shifters = new SmbPitchShifter[Channels];
        for (int ch = 0; ch < Channels; ch++)
        {
            _shifters[ch] = new SmbPitchShifter();
        }

        _analysis = new float[AnalysisWindow];
        _analysisFill = 0;
        _sinceAnalysis = 0;
        _targetShift = 0;
        _currentShift = 0;
        DetectedNote = null;
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        int channels = Channels;
        int frames = samples.Length / channels;
        int offset = 0;
        while (offset < frames)
        {
            // 調べ直しの区切りまでを 1 回分として処理する（区切りごとに音程の変化量を更新する）
            int count = Math.Min(frames - offset, AnalysisHop - _sinceAnalysis);
            Span<float> block = samples.Slice(offset * channels, count * channels);
            PushAnalysis(block, count);
            Shift(block, count);
            offset += count;
        }
    }

    /// <summary>モノラルにまとめて解析用の窓に足し、区切りに達したら音程を調べ直す。</summary>
    private void PushAnalysis(ReadOnlySpan<float> block, int count)
    {
        int channels = Channels;
        // 窓を左へずらして新しい分を後ろに足す
        int keep = Math.Min(_analysisFill, AnalysisWindow - count);
        Array.Copy(_analysis, _analysisFill - keep, _analysis, 0, keep);
        for (int f = 0; f < count; f++)
        {
            float sum = 0;
            for (int ch = 0; ch < channels; ch++)
            {
                sum += block[f * channels + ch];
            }

            _analysis[keep + f] = sum / channels;
        }

        _analysisFill = keep + count;
        _sinceAnalysis += count;
        if (_sinceAnalysis < AnalysisHop)
        {
            return;
        }

        _sinceAnalysis = 0;
        double? frequency = _analysisFill == AnalysisWindow
            ? PitchDetector.Detect(_analysis, SampleRate, MinHz, MaxHz)
            : null;
        DetectedNote = frequency is double hz ? 69 + 12 * Math.Log2(hz / 440.0) : null;
        _targetShift = DesiredShift(DetectedNote, Key, Scale, Param(2) / 100.0);
        _currentShift += (_targetShift - _currentShift) * SmoothingFactor(Param(3), AnalysisHop, SampleRate);
    }

    /// <summary>各チャンネルの音程を今の変化量だけ変える。</summary>
    private void Shift(Span<float> block, int count)
    {
        int channels = Channels;
        if (_channelBuffer.Length < count)
        {
            _channelBuffer = new float[AnalysisHop];
        }

        Span<float> buffer = _channelBuffer.AsSpan(0, count);
        // 変化が小さいときも処理を通す（遅れを一定にして、補正の始まりと終わりで音が飛ばないようにする）
        float ratio = Math.Abs(_currentShift) < MinCorrection ? 1f : (float)Math.Pow(2, _currentShift / 12.0);
        for (int ch = 0; ch < channels; ch++)
        {
            for (int f = 0; f < count; f++)
            {
                buffer[f] = block[f * channels + ch];
            }

            _shifters[ch].PitchShift(ratio, count, FftSize, Oversampling, SampleRate, buffer);
            for (int f = 0; f < count; f++)
            {
                block[f * channels + ch] = buffer[f] * ShifterGainCompensation;
            }
        }
    }
}
