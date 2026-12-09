using NAudio.Wave;

namespace MusicSoftware.Audio.Platform;

/// <summary>開いた音声ファイルの扱いの補助。</summary>
public static class AudioFileStreams
{
    /// <summary>
    /// サンプル（float）として読む形にする。既にサンプルとして読めるもの（Windows の AudioFileReader）はそのまま使い、
    /// それ以外は変換をはさむ。
    /// </summary>
    /// <param name="stream">開いたファイル</param>
    public static ISampleProvider AsSamples(this WaveStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return stream as ISampleProvider ?? stream.ToSampleProvider();
    }
}
