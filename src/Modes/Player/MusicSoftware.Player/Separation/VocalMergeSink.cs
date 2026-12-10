namespace MusicSoftware.Player.Separation;

/// <summary>
/// ボーカルの扱いに合わせて、モデルの出力（ドラム・ベース・その他・ボーカルの順。6パート版はそのあとにギター・ピアノ）を書き込み先へ振り分ける。
/// あわせてパートごとの音の強さ（2乗和）を数え、自動判定に使う。パート数を N とする（4 か 6）。
/// <list type="bullet">
/// <item><see cref="StemVocalMode.Present"/>：そのまま 0～N-1 に書く。</item>
/// <item><see cref="StemVocalMode.Absent"/>：ドラム 0・ベース 1、「その他＋ボーカル」を 2 に書き、ボーカルより後のパート（ギター・ピアノ）は1つ前へ詰める（N-1 個）。</item>
/// <item><see cref="StemVocalMode.Auto"/>：0～N-1 に書き、さらに「その他＋ボーカル」を N に書く（あとでどちらを残すか決める）。</item>
/// </list>
/// 分離の処理は区間ごとに、その他（2）→ボーカル（3）の順に同じ長さで書く。
/// </summary>
public sealed class VocalMergeSink : IStemSink
{
    private const int OtherStem = (int)StemKind.Other;
    private const int VocalStem = (int)StemKind.Vocals;

    /// <summary>扱えるいちばん少ないパート数（ボーカルまである）</summary>
    public const int MinStemCount = VocalStem + 1;

    private readonly IStemSink _inner;
    private readonly StemVocalMode _mode;
    private readonly int _stemCount;
    private readonly double[] _energy;
    private float[] _otherLeft = Array.Empty<float>();
    private float[] _otherRight = Array.Empty<float>();
    private int _otherFrames = -1;

    /// <summary>作成する。</summary>
    /// <param name="inner">書き込み先</param>
    /// <param name="mode">ボーカルの扱い</param>
    /// <param name="stemCount">モデルのパート数（省略時は 4）</param>
    public VocalMergeSink(IStemSink inner, StemVocalMode mode, int stemCount = 4)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        CheckStemCount(stemCount);
        _mode = mode;
        _stemCount = stemCount;
        _energy = new double[stemCount];
    }

    /// <summary>書き込み先に必要な数（パート数 N に対して、ありは N、なしは N-1、自動は N＋まとめた分1）</summary>
    public static int OutputCount(StemVocalMode mode, int stemCount = 4)
    {
        CheckStemCount(stemCount);
        return mode switch
        {
            StemVocalMode.Present => stemCount,
            StemVocalMode.Absent => stemCount - 1,
            StemVocalMode.Auto => stemCount + 1,
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
    }

    /// <summary>まとめた「その他＋ボーカル」を書く番号（ありは -1、なしはその他の番号、自動はパート数）</summary>
    public static int MergedIndex(StemVocalMode mode, int stemCount = 4)
    {
        CheckStemCount(stemCount);
        return mode switch
        {
            StemVocalMode.Present => -1,
            StemVocalMode.Absent => OtherStem,
            StemVocalMode.Auto => stemCount,
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
    }

    private static void CheckStemCount(int stemCount)
    {
        if (stemCount < MinStemCount)
        {
            throw new ArgumentOutOfRangeException(nameof(stemCount), $"パート数は {MinStemCount} 以上が必要です（{stemCount}）。");
        }
    }

    /// <summary>ボーカルの音の強さ（2乗和）</summary>
    public double VocalEnergy => _energy[VocalStem];

    /// <summary>全パートの音の強さ（2乗和）</summary>
    public double TotalEnergy => _energy.Sum();

    /// <inheritdoc />
    public void Write(int stem, ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        _energy[stem] += SumOfSquares(left) + SumOfSquares(right);
        if (_mode == StemVocalMode.Present)
        {
            _inner.Write(stem, left, right);
            return;
        }

        if (stem == OtherStem)
        {
            KeepOther(left, right);
            if (_mode == StemVocalMode.Auto)
            {
                _inner.Write(stem, left, right);
            }

            return;
        }

        if (stem != VocalStem)
        {
            // なしのときは、ボーカルより後のパート（ギター・ピアノ）を1つ前へ詰める
            _inner.Write(_mode == StemVocalMode.Absent && stem > VocalStem ? stem - 1 : stem, left, right);
            return;
        }

        if (_mode == StemVocalMode.Auto)
        {
            _inner.Write(stem, left, right);
        }

        WriteMerged(left, right);
    }

    private void KeepOther(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        if (_otherLeft.Length < left.Length)
        {
            _otherLeft = new float[left.Length];
            _otherRight = new float[left.Length];
        }

        left.CopyTo(_otherLeft);
        right.CopyTo(_otherRight);
        _otherFrames = left.Length;
    }

    private void WriteMerged(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        if (_otherFrames != left.Length)
        {
            throw new InvalidOperationException("ボーカルの前に、同じ長さのその他のパートが書かれていません。");
        }

        for (int i = 0; i < left.Length; i++)
        {
            _otherLeft[i] += left[i];
            _otherRight[i] += right[i];
        }

        _otherFrames = -1;
        _inner.Write(MergedIndex(_mode, _stemCount), _otherLeft.AsSpan(0, left.Length), _otherRight.AsSpan(0, left.Length));
    }

    private static double SumOfSquares(ReadOnlySpan<float> values)
    {
        double sum = 0;
        foreach (float v in values)
        {
            sum += (double)v * v;
        }

        return sum;
    }
}
