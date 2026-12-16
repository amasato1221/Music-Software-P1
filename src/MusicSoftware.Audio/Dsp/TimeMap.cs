namespace MusicSoftware.Audio.Dsp;

/// <summary>
/// 元の音の位置（フレーム）と、編集後の位置を対応させる折れ線。
/// 点と点の間は一定の割合で伸び縮みする。作成後は変更しない。
/// オーディオ編集のタイミング補正とシーケンサーの音声クリップのテンポ合わせ（Issue #166）で共用する。
/// </summary>
public sealed class TimeMap
{
    private readonly double[] _source;
    private readonly double[] _target;

    /// <summary>作成する。点は (0, 0) から始まり、元の位置も編集後の位置も増えていくこと。</summary>
    /// <param name="points">対応点（元の位置, 編集後の位置）。2つ以上</param>
    public TimeMap(IReadOnlyList<(double Source, double Target)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < 2)
        {
            throw new ArgumentException("対応点は2つ以上にしてください。", nameof(points));
        }

        if (points[0].Source != 0 || points[0].Target != 0)
        {
            throw new ArgumentException("最初の対応点は (0, 0) にしてください。", nameof(points));
        }

        _source = new double[points.Count];
        _target = new double[points.Count];
        for (int i = 0; i < points.Count; i++)
        {
            if (i > 0 && (points[i].Source <= points[i - 1].Source || points[i].Target <= points[i - 1].Target))
            {
                throw new ArgumentException("対応点は元の位置・編集後の位置とも増えていくようにしてください。", nameof(points));
            }

            _source[i] = points[i].Source;
            _target[i] = points[i].Target;
        }
    }

    /// <summary>長さを変えない、何もしない対応（長さ <paramref name="frames"/>、1 以上）</summary>
    public static TimeMap Identity(int frames) => new(new[] { (0.0, 0.0), ((double)Math.Max(1, frames), (double)Math.Max(1, frames)) });

    /// <summary>元の長さ（最後の点の元の位置）</summary>
    public double SourceLength => _source[^1];

    /// <summary>編集後の長さ（最後の点の編集後の位置）</summary>
    public double TargetLength => _target[^1];

    /// <summary>対応点の数</summary>
    public int Count => _source.Length;

    /// <summary>何もしない対応か（すべての点で元の位置＝編集後の位置）</summary>
    public bool IsIdentity
    {
        get
        {
            for (int i = 0; i < _source.Length; i++)
            {
                if (Math.Abs(_source[i] - _target[i]) > 1e-9)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>元の位置 → 編集後の位置。範囲の外は端の区間の割合で延ばす。</summary>
    public double ToTarget(double source) => Interpolate(_source, _target, source);

    /// <summary>編集後の位置 → 元の位置。範囲の外は端の区間の割合で延ばす。</summary>
    public double ToSource(double target) => Interpolate(_target, _source, target);

    private static double Interpolate(double[] from, double[] to, double x)
    {
        // x を含む区間（範囲外なら端の区間）を探す
        int i = Array.BinarySearch(from, x);
        if (i < 0)
        {
            i = ~i - 1;
        }

        i = Math.Clamp(i, 0, from.Length - 2);
        double ratio = (to[i + 1] - to[i]) / (from[i + 1] - from[i]);
        return to[i] + (x - from[i]) * ratio;
    }
}
