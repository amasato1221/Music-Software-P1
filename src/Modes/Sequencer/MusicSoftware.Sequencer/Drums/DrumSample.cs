using NAudio.Wave;

namespace MusicSoftware.Sequencer.Drums;

/// <summary>ドラムの音1つ分のデータ（48kHz・ステレオ・float、左右交互）。読み取り専用で共有する。</summary>
public sealed class DrumSample
{
    /// <summary>サンプリング周波数</summary>
    public const int SampleRate = 48000;

    /// <summary>チャンネル数</summary>
    public const int Channels = 2;

    /// <summary>1音の長さの上限（秒）。長いファイルはここで切る</summary>
    public const double MaxSeconds = 10;

    /// <summary>作成する。</summary>
    /// <param name="data">左右交互のデータ（長さは偶数）</param>
    public DrumSample(float[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length % Channels != 0)
        {
            throw new ArgumentException("左右のデータの数がそろっていません。", nameof(data));
        }

        Data = data;
    }

    /// <summary>左右交互のデータ</summary>
    public float[] Data { get; }

    /// <summary>フレーム数（左右1組で1フレーム）</summary>
    public int Frames => Data.Length / Channels;

    /// <summary>WAV ファイルを読み込む。読めない形式なら例外（InvalidDataException など）を投げる。</summary>
    public static DrumSample Load(string path)
    {
        using var reader = new WaveFileReader(path);
        return FromProvider(reader.ToSampleProvider());
    }

    /// <summary>音のデータから作る（48kHz・ステレオに変換し、長さの上限で切る）。</summary>
    public static DrumSample FromProvider(ISampleProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        int channels = provider.WaveFormat.Channels;
        int rate = provider.WaveFormat.SampleRate;
        if (channels < 1 || rate < 1)
        {
            throw new InvalidDataException("音の形式が正しくありません。");
        }

        // 元の形式のまま上限の長さまで読む
        int maxFrames = (int)(MaxSeconds * rate);
        var source = new List<float>();
        var buffer = new float[4096 * channels];
        int read;
        while (source.Count < maxFrames * channels && (read = provider.Read(buffer.AsSpan())) > 0)
        {
            source.AddRange(buffer.AsSpan(0, read).ToArray());
        }

        int frames = Math.Min(source.Count / channels, maxFrames);
        return new DrumSample(Resample(source, channels, frames, rate));
    }

    /// <summary>直線補間で 48kHz・ステレオにする（3チャンネル以上は先頭の2つを使う）。</summary>
    internal static float[] Resample(IReadOnlyList<float> source, int channels, int frames, int rate)
    {
        double step = (double)rate / SampleRate;
        int outFrames = frames == 0 ? 0 : Math.Max(1, (int)Math.Floor((frames - 1) / step) + 1);
        var output = new float[outFrames * Channels];
        for (int i = 0; i < outFrames; i++)
        {
            double pos = i * step;
            int index = (int)pos;
            double frac = pos - index;
            int next = Math.Min(index + 1, frames - 1);
            for (int ch = 0; ch < Channels; ch++)
            {
                int src = channels == 1 ? 0 : ch;
                float a = source[(index * channels) + src];
                float b = source[(next * channels) + src];
                output[(i * Channels) + ch] = (float)(a + ((b - a) * frac));
            }
        }

        return output;
    }
}
