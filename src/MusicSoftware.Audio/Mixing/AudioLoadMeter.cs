using System.Diagnostics;

namespace MusicSoftware.Audio.Mixing;

/// <summary>前回読んでからの音声処理の負荷。</summary>
/// <param name="Load">処理にかかった時間 ÷ 作った音の長さ（0～。1 以上は追いついていない）。何も処理していなければ 0</param>
/// <param name="Dropouts">起動してからの音切れの回数（1 回分の処理がその音の長さ以上かかった回数）</param>
public readonly record struct AudioLoadReading(double Load, long Dropouts);

/// <summary>
/// 音声処理の負荷と音切れの目安を数える（docs/02_詳細設計書.md 2.25、Issue #189）。
/// 出力の機器が音を求めるたびに（<see cref="AudioMixer.Read"/>）、かかった時間と作った音の長さを <see cref="Record"/> で加える。
/// 1 回分の処理がその音の長さ以上かかったら、機器へ渡すのが間に合わず音が途切れたとみなして数える
/// （機器から本当の音切れは取れないため、目安）。音のスレッドから <see cref="Record"/>、画面のスレッドから <see cref="Take"/> を呼んでよい。
/// </summary>
public sealed class AudioLoadMeter
{
    private readonly long _frequency;
    private long _busyTicks;
    private long _audioTicks;
    private long _dropouts;

    /// <summary>作成する。</summary>
    /// <param name="frequency">時刻の 1 秒あたりの刻み（既定は <see cref="Stopwatch.Frequency"/>）</param>
    public AudioLoadMeter(long frequency = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frequency);
        _frequency = frequency == 0 ? Stopwatch.Frequency : frequency;
    }

    /// <summary>起動してからの音切れの回数</summary>
    public long Dropouts => Interlocked.Read(ref _dropouts);

    /// <summary>
    /// 1 回分の処理を加える。
    /// </summary>
    /// <param name="elapsedTicks">処理にかかった時間（刻み。負は 0）</param>
    /// <param name="frames">作った音のフレーム数（0 以下は何もしない）</param>
    /// <param name="sampleRate">サンプリング周波数（0 以下は何もしない）</param>
    public void Record(long elapsedTicks, int frames, int sampleRate)
    {
        if (frames <= 0 || sampleRate <= 0)
        {
            return;
        }

        long busy = Math.Max(0, elapsedTicks);
        long audio = Math.Max(1, frames * _frequency / sampleRate);
        Interlocked.Add(ref _busyTicks, busy);
        Interlocked.Add(ref _audioTicks, audio);
        if (busy >= audio)
        {
            Interlocked.Increment(ref _dropouts);
        }
    }

    /// <summary>前回からの負荷と、起動してからの音切れの回数を返し、負荷の分を消す。</summary>
    public AudioLoadReading Take()
    {
        long busy = Interlocked.Exchange(ref _busyTicks, 0);
        long audio = Interlocked.Exchange(ref _audioTicks, 0);
        return new AudioLoadReading(audio > 0 ? (double)busy / audio : 0, Dropouts);
    }
}
