using NAudio.Wave;

namespace MusicSoftware.Player.Separation;

/// <summary>
/// 分離したパートを WAV（32bit 浮動小数点・ステレオ）に書く。Dispose でヘッダーを確定し、書き込み先も閉じる
/// （NAudio 3 の WaveFileWriter は渡したストリームを閉じないため）。
/// </summary>
public sealed class WavStemSink : IStemSink, IDisposable
{
    private readonly IReadOnlyList<Stream> _streams;
    private readonly WaveFileWriter[] _writers;
    private float[] _buffer = Array.Empty<float>();

    /// <summary>作成する。</summary>
    /// <param name="streams">パートごとの書き込み先（モデルの出力の順）</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    public WavStemSink(IReadOnlyList<Stream> streams, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(streams);
        WaveFormat format = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
        _streams = streams;
        _writers = streams.Select(s => new WaveFileWriter(s, format)).ToArray();
    }

    /// <inheritdoc />
    public void Write(int stem, ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        int frames = left.Length;
        if (_buffer.Length < frames * 2)
        {
            _buffer = new float[frames * 2];
        }

        for (int f = 0; f < frames; f++)
        {
            _buffer[f * 2] = left[f];
            _buffer[f * 2 + 1] = right[f];
        }

        _writers[stem].WriteSamples(_buffer, 0, frames * 2);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (WaveFileWriter writer in _writers)
        {
            writer.Dispose();
        }

        foreach (Stream stream in _streams)
        {
            stream.Dispose();
        }
    }
}
