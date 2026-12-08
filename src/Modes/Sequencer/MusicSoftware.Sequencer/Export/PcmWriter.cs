using NAudio.Wave;

namespace MusicSoftware.Sequencer.Export;

/// <summary>
/// float（-1～1、ステレオ交互）を指定の形式で WAV／AIFF に書く。ストリームは閉じない
/// （NAudio の WaveFileWriter(Stream) は Dispose してもストリームを閉じないため、呼び出し側で閉じる）。
/// </summary>
public sealed class PcmWriter : IDisposable
{
    private readonly Stream _writer;
    private readonly int _bits;
    private readonly bool _float;
    private readonly TpdfDither? _dither;
    private byte[] _bytes = Array.Empty<byte>();

    /// <summary>作成する。</summary>
    /// <param name="output">書き先</param>
    /// <param name="format">形式（MP3 は 16bit の WAV として書く）</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="dither">ディザ（16bit のときだけ使う。null ならかけない）</param>
    public PcmWriter(Stream output, AudioFormat format, int sampleRate, TpdfDither? dither)
    {
        ArgumentNullException.ThrowIfNull(output);
        _bits = ExportOptions.BitsOf(format);
        _float = format == AudioFormat.Wav32Float;
        _dither = _bits == 16 ? dither : null;
        WaveFormat waveFormat = _float ? WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2) : new WaveFormat(sampleRate, _bits, 2);
        bool aiff = format is AudioFormat.Aiff16 or AudioFormat.Aiff24;
        _writer = aiff ? new AiffFileWriter(new NonClosingStream(output), waveFormat) : new WaveFileWriter(output, waveFormat);
    }

    /// <summary>書いたフレーム数</summary>
    public long FramesWritten { get; private set; }

    /// <summary>書く。</summary>
    public void Write(ReadOnlySpan<float> samples)
    {
        int needed = samples.Length * (_bits / 8);
        if (_bytes.Length < needed)
        {
            _bytes = new byte[needed];
        }

        int count = Encode(samples, _bytes, _bits, _float, _dither);
        _writer.Write(_bytes, 0, count);
        FramesWritten += samples.Length / 2;
    }

    /// <inheritdoc />
    public void Dispose() => _writer.Dispose();

    /// <summary>float をリトルエンディアンの PCM に変換する。</summary>
    /// <returns>書いたバイト数</returns>
    internal static int Encode(ReadOnlySpan<float> samples, byte[] bytes, int bits, bool isFloat, TpdfDither? dither)
    {
        int pos = 0;
        foreach (float sample in samples)
        {
            if (isFloat)
            {
                BitConverter.TryWriteBytes(bytes.AsSpan(pos, 4), sample);
                pos += 4;
                continue;
            }

            float s = dither is null ? sample : sample + dither.NextNoise();
            s = Math.Clamp(s, -1f, 1f);
            if (bits == 16)
            {
                short v = (short)Math.Round(s * short.MaxValue);
                bytes[pos++] = (byte)v;
                bytes[pos++] = (byte)(v >> 8);
            }
            else
            {
                int v = (int)Math.Round(s * 8_388_607);
                bytes[pos++] = (byte)v;
                bytes[pos++] = (byte)(v >> 8);
                bytes[pos++] = (byte)(v >> 16);
            }
        }

        return pos;
    }

    /// <summary>AiffFileWriter が Dispose でストリームを閉じないようにする包み。</summary>
    internal sealed class NonClosingStream(Stream inner) : Stream
    {
        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => inner.CanSeek;

        public override bool CanWrite => inner.CanWrite;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            // 中のストリームは閉じない
            inner.Flush();
        }
    }
}
