using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.AudioEdit.Pitch;

/// <summary>
/// 音程の時間変化（ピッチの線）。<see cref="PitchAnalyzer.HopSize"/> サンプルごとに1つの値を持つ。
/// 音程が決まらない所（無音・雑音・和音）は NaN。
/// </summary>
public sealed class PitchTrack
{
    private readonly float[] _notes;

    /// <summary>作成する。</summary>
    /// <param name="notes">各区切りの音程（小数のノート番号、69 = A4。音程がない所は NaN）</param>
    /// <param name="sampleRate">元の音のサンプリング周波数</param>
    public PitchTrack(float[] notes, int sampleRate)
    {
        _notes = notes ?? throw new ArgumentNullException(nameof(notes));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        SampleRate = sampleRate;
    }

    /// <summary>元の音のサンプリング周波数</summary>
    public int SampleRate { get; }

    /// <summary>区切りの数</summary>
    public int FrameCount => _notes.Length;

    /// <summary>1区切りの長さ（秒）</summary>
    public double FrameSeconds => (double)PitchAnalyzer.HopSize / SampleRate;

    /// <summary>その区切りの音程（範囲外・音程なしは NaN）</summary>
    public float this[int frame] => frame >= 0 && frame < _notes.Length ? _notes[frame] : float.NaN;

    /// <summary>その区切りに音程があるか</summary>
    public bool IsVoiced(int frame) => !float.IsNaN(this[frame]);
}

/// <summary>
/// 録音した単音（歌・楽器）の音程を、短い区切りごとに調べる（正規化自己相関法 NSDF を FFT で速く計算）。
/// 和音や雑音は音程が決まらないため NaN になる。
/// </summary>
public static class PitchAnalyzer
{
    /// <summary>区切りの間隔（サンプル数。48kHz で 10ms）</summary>
    public const int HopSize = 480;

    /// <summary>1回に調べる長さ（サンプル数）</summary>
    public const int WindowSize = 2048;

    /// <summary>調べる最低の周波数（Hz）</summary>
    public const double MinHz = 70;

    /// <summary>調べる最高の周波数（Hz）</summary>
    public const double MaxHz = 1000;

    /// <summary>これより小さい音（RMS）は調べない</summary>
    public const double SilenceRms = 0.01;

    /// <summary>はっきりした周期とみなす相関の強さ</summary>
    public const double MinClarity = 0.7;

    private const int FftSize = WindowSize * 2;

    /// <summary>モノラルの音全体の音程を調べる。</summary>
    public static PitchTrack Analyze(float[] mono, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(mono);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        int frames = (mono.Length + HopSize - 1) / HopSize;
        var notes = new float[frames];
        Parallel.For(0, frames, () => new Workspace(), (frame, _, work) =>
        {
            // 区切りの中心に窓の中心を合わせる
            int start = frame * HopSize + HopSize / 2 - WindowSize / 2;
            for (int i = 0; i < WindowSize; i++)
            {
                int index = start + i;
                work.Window[i] = index >= 0 && index < mono.Length ? mono[index] : 0f;
            }

            double? hz = DetectFrequency(work, sampleRate);
            notes[frame] = hz is double f ? (float)(69 + 12 * Math.Log2(f / 440.0)) : float.NaN;
            return work;
        }, _ => { });

        return new PitchTrack(notes, sampleRate);
    }

    /// <summary>1つの窓の基本周波数を求める（無音・周期がはっきりしないときは null）。</summary>
    public static double? DetectFrequency(ReadOnlySpan<float> window, int sampleRate)
    {
        if (window.Length != WindowSize)
        {
            throw new ArgumentException($"窓の長さは {WindowSize} にしてください。", nameof(window));
        }

        var work = new Workspace();
        window.CopyTo(work.Window);
        return DetectFrequency(work, sampleRate);
    }

    private static double? DetectFrequency(Workspace work, int sampleRate)
    {
        int n = WindowSize;
        float[] x = work.Window;

        // 直流分を取り除き、音の大きさを調べる
        double mean = 0;
        for (int i = 0; i < n; i++)
        {
            mean += x[i];
        }

        mean /= n;
        double energy = 0;
        for (int i = 0; i < n; i++)
        {
            x[i] -= (float)mean;
            energy += (double)x[i] * x[i];
        }

        if (Math.Sqrt(energy / n) < SilenceRms)
        {
            return null;
        }

        // 自己相関 r(τ) = IFFT(|FFT(x)|²)。2 倍の長さに 0 を足して、ぐるっと回った分が混ざらないようにする
        Array.Clear(work.Real);
        Array.Clear(work.Imag);
        Array.Copy(x, work.Real, n);
        Fft.Transform(work.Real, work.Imag);
        for (int k = 0; k < FftSize; k++)
        {
            work.Real[k] = work.Real[k] * work.Real[k] + work.Imag[k] * work.Imag[k];
            work.Imag[k] = 0;
        }

        // パワースペクトルは実数・左右対称なので、もう一度 FFT して N で割れば逆変換になる
        Fft.Transform(work.Real, work.Imag);

        // m(τ) = Σ x[i]² + x[i+τ]²（i = 0 … n-1-τ）を累積和で求める
        double[] squares = work.Squares;
        squares[0] = 0;
        for (int i = 0; i < n; i++)
        {
            squares[i + 1] = squares[i] + (double)x[i] * x[i];
        }

        int minLag = Math.Max(2, (int)(sampleRate / MaxHz));
        int maxLag = Math.Min(n / 2, (int)(sampleRate / MinHz) + 1);
        double[] nsdf = work.Nsdf;
        double best = 0;
        for (int lag = minLag - 1; lag <= maxLag + 1; lag++)
        {
            double acf = work.Real[lag] / FftSize;
            double m = squares[n - lag] + (squares[n] - squares[lag]);
            nsdf[lag] = 2 * acf / Math.Max(m, 1e-12);
            if (lag >= minLag && lag <= maxLag)
            {
                best = Math.Max(best, nsdf[lag]);
            }
        }

        if (best < MinClarity)
        {
            return null;
        }

        // 一番強い山の 9 割以上ある最初の山（＝基本周期）を選び、放物線で頂点を補間する
        for (int lag = minLag; lag <= maxLag; lag++)
        {
            bool isPeak = nsdf[lag] >= nsdf[lag - 1] && nsdf[lag] >= nsdf[lag + 1];
            if (isPeak && nsdf[lag] >= best * 0.9)
            {
                double a = nsdf[lag - 1];
                double b = nsdf[lag];
                double c = nsdf[lag + 1];
                double denominator = Math.Min(a - 2 * b + c, -1e-12);
                double shift = 0.5 * (a - c) / denominator;
                return sampleRate / (lag + shift);
            }
        }

        // 範囲の端で上り坂のまま終わる（調べる範囲より低い音など）ときは山がない
        return null;
    }

    /// <summary>スレッドごとの作業用の配列。</summary>
    private sealed class Workspace
    {
        public float[] Window { get; } = new float[WindowSize];

        public float[] Real { get; } = new float[FftSize];

        public float[] Imag { get; } = new float[FftSize];

        public double[] Squares { get; } = new double[WindowSize + 1];

        public double[] Nsdf { get; } = new double[WindowSize / 2 + 2];
    }
}
