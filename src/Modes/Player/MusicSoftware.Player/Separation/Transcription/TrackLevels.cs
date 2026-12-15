
namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>
/// パートの大きさの比から、変換したトラックの音量を決める（原曲の音量バランスに近づけるため）。
/// いちばん大きいパートを <see cref="MaxVolume"/> にし、ほかはその大きさ（実効値）の比をかける。
/// </summary>
public static class TrackLevels
{
    /// <summary>大きさを測るときのサンプリング周波数（軽くするため低め）</summary>
    public const int SampleRate = 11025;

    /// <summary>いちばん大きいパートの音量（シーケンサーのトラックの既定と同じ）</summary>
    public const double MaxVolume = 0.8;

    /// <summary>音量の下限の比（とても小さいパートも少しは聞こえるように）</summary>
    public const double MinRatio = 0.1;

    /// <summary>実効値（RMS）。空なら 0。</summary>
    public static double Rms(ReadOnlySpan<float> audio)
    {
        if (audio.IsEmpty)
        {
            return 0;
        }

        double sum = 0;
        foreach (float v in audio)
        {
            sum += (double)v * v;
        }

        return Math.Sqrt(sum / audio.Length);
    }

    /// <summary>
    /// 音量を決める。<paramref name="levels"/> はパートごとの実効値（音声のままのパートも基準に含める）。
    /// <paramref name="applies"/> が false のパート、またはどのパートも無音のときは null（受け取る側の既定のまま）。
    /// </summary>
    public static IReadOnlyList<double?> Volumes(IReadOnlyList<double> levels, IReadOnlyList<bool> applies)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(applies);
        if (levels.Count != applies.Count)
        {
            throw new ArgumentException("パートの数がそろっていません。", nameof(applies));
        }

        double loudest = levels.Count == 0 ? 0 : levels.Max();
        return levels
            .Select((level, i) => applies[i] && loudest > 0
                ? (double?)Math.Round(MaxVolume * Math.Clamp(level / loudest, MinRatio, 1), 3)
                : null)
            .ToList();
    }
}
