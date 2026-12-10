using MusicSoftware.Player.Separation.Transcription;
using NAudio.Wave;

namespace MusicSoftware.Player.Separation.Slicing;

/// <summary>切り出した音（左右交互に並んだ値）。</summary>
/// <param name="Samples">値（チャンネルが交互に並ぶ）</param>
/// <param name="SampleRate">サンプリング周波数</param>
/// <param name="Channels">チャンネル数</param>
public sealed record SliceAudio(float[] Samples, int SampleRate, int Channels)
{
    /// <summary>始まりのフェードの秒数（立ち上がりを残すため短く）</summary>
    public const double FadeInSeconds = 0.002;

    /// <summary>終わりのフェードの秒数（プツッという音を防ぐ）</summary>
    public const double FadeOutSeconds = 0.01;

    /// <summary>フレーム数（1チャンネル分の長さ）</summary>
    public int Frames => Samples.Length / Channels;

    /// <summary>
    /// 両端に短いフェードを付けた写しを返す（フェードが長さの半分を超えるときは半分にする）。
    /// </summary>
    public SliceAudio WithFades()
    {
        var copy = (float[])Samples.Clone();
        int frames = Frames;
        int fadeIn = Math.Min(frames / 2, (int)(FadeInSeconds * SampleRate));
        int fadeOut = Math.Min(frames / 2, (int)(FadeOutSeconds * SampleRate));
        for (int f = 0; f < frames; f++)
        {
            double gain = 1;
            if (f < fadeIn)
            {
                gain = (double)f / fadeIn;
            }

            int fromEnd = frames - 1 - f;
            if (fromEnd < fadeOut)
            {
                gain = Math.Min(gain, (double)fromEnd / fadeOut);
            }

            for (int c = 0; c < Channels; c++)
            {
                copy[f * Channels + c] *= (float)gain;
            }
        }

        return this with { Samples = copy };
    }

    /// <summary>一度だけ鳴らす音（試聴用）</summary>
    public ISampleProvider ToProvider() => new OneShot(this);

    /// <summary>WAV（32bit float）として書き出す。ストリームは閉じない。</summary>
    public void WriteWav(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        // NAudio 3 の WaveFileWriter は渡したストリームを閉じない（閉じるのは呼び出し側）
        using var writer = new WaveFileWriter(stream, WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, Channels));
        writer.WriteSamples(Samples, 0, Samples.Length);
    }

    /// <summary>
    /// WAV ファイルの一部を読む（開始はファイルの長さに収め、終わりがファイルより後ならファイルの終わりまで）。
    /// </summary>
    /// <param name="path">WAV ファイル</param>
    /// <param name="startSeconds">開始（秒）</param>
    /// <param name="endSeconds">終了（秒）</param>
    public static SliceAudio Read(string path, double startSeconds, double endSeconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var reader = new WaveFileReader(path);
        WaveFormat format = reader.WaveFormat;
        long totalFrames = reader.Length / format.BlockAlign;
        long from = Math.Clamp((long)(startSeconds * format.SampleRate), 0, totalFrames);
        long to = Math.Max(from, (long)Math.Ceiling(endSeconds * format.SampleRate));
        reader.Position = from * format.BlockAlign;
        ISampleProvider samples = reader.ToSampleProvider();
        var result = new float[(to - from) * format.Channels];
        int filled = 0;
        int read;
        do
        {
            read = samples.Read(result.AsSpan(filled));
            filled += read;
        }
        while (read > 0 && filled < result.Length);

        Array.Resize(ref result, filled);
        return new SliceAudio(result, format.SampleRate, format.Channels);
    }

    /// <summary>分析用にモノラル・<see cref="SliceDetector.SampleRate"/> で読む。</summary>
    public static float[] ReadMono(string path, CancellationToken cancel) => StemAudioReader.ReadMono(path, SliceDetector.SampleRate, cancel);

    /// <summary>最後まで一度だけ鳴らす。</summary>
    private sealed class OneShot(SliceAudio audio) : ISampleProvider
    {
        private int _position;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(audio.SampleRate, audio.Channels);

        public int Read(Span<float> buffer)
        {
            int n = Math.Min(buffer.Length, audio.Samples.Length - _position);
            audio.Samples.AsSpan(_position, n).CopyTo(buffer);
            _position += n;
            return n;
        }
    }
}
