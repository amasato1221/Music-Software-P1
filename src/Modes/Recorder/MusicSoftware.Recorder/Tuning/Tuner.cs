using MusicSoftware.Audio.Dsp;
namespace MusicSoftware.Recorder.Tuning;

/// <summary>
/// 入力をためて、一定量ごとに音程を調べる。重い計算は音声スレッドでなく scheduler（既定はスレッドプール）で行う。
/// 前回の計算が終わっていなければ、その回は飛ばす。
/// </summary>
public sealed class Tuner
{
    /// <summary>1回の解析に使うサンプル数</summary>
    public const int WindowSize = 4096;

    private readonly Action<Action> _scheduler;
    private readonly float[] _window = new float[WindowSize];
    private int _filled;
    private int _busy;

    /// <summary>作成する。</summary>
    /// <param name="scheduler">解析を実行する場所（テストでは同期実行に差し替える）</param>
    public Tuner(Action<Action>? scheduler = null)
    {
        _scheduler = scheduler ?? (a => ThreadPool.QueueUserWorkItem(_ => a()));
    }

    /// <summary>解析が終わったとき発生する。検出できなければ null（scheduler のスレッドから呼ばれる）。</summary>
    public event EventHandler<TunerReading?>? ReadingAvailable;

    /// <summary>入力を加える（音声スレッド）。チャンネルは平均してモノラルにする。</summary>
    public void Push(ReadOnlySpan<float> samples, int channels, int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(channels, 0);
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            float sum = 0;
            for (int ch = 0; ch < channels; ch++)
            {
                sum += samples[f * channels + ch];
            }

            _window[_filled++] = sum / channels;
            if (_filled == WindowSize)
            {
                _filled = 0;
                StartAnalysis(sampleRate);
            }
        }
    }

    private void StartAnalysis(int sampleRate)
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            return;  // 前回の計算中
        }

        float[] copy = (float[])_window.Clone();
        _scheduler(() =>
        {
            try
            {
                double? frequency = PitchDetector.Detect(copy, sampleRate);
                ReadingAvailable?.Invoke(this, frequency is double f ? TunerReading.FromFrequency(f) : null);
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        });
    }
}
