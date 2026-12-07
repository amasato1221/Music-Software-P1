using System.Buffers.Binary;
using NAudio.Wave;

namespace MusicSoftware.Audio.Dsp;

/// <summary>録音デバイスから届いたバイト列を float サンプルに変換する。</summary>
public static class SampleConverter
{
    /// <summary>WAVE_FORMAT_EXTENSIBLE の「浮動小数点」を表す GUID</summary>
    private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    /// <summary>
    /// バイト列を float（-1～1）に変換して destination に書く。
    /// </summary>
    /// <returns>書いたサンプル数</returns>
    /// <exception cref="NotSupportedException">対応していない形式</exception>
    public static int ToFloat(ReadOnlySpan<byte> source, WaveFormat format, Span<float> destination)
    {
        ArgumentNullException.ThrowIfNull(format);
        int bytesPerSample = format.BitsPerSample / 8;
        if (bytesPerSample <= 0)
        {
            throw new NotSupportedException("サンプルのビット数が不正です。");
        }

        int count = Math.Min(source.Length / bytesPerSample, destination.Length);
        bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
            || (format.Encoding == WaveFormatEncoding.Extensible && format.BitsPerSample == 32 && IsExtensibleFloat(format));

        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> s = source.Slice(i * bytesPerSample, bytesPerSample);
            destination[i] = (isFloat, format.BitsPerSample) switch
            {
                (true, 32) => BinaryPrimitives.ReadSingleLittleEndian(s),
                (false, 16) => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                (false, 24) => (((s[2] << 24) | (s[1] << 16) | (s[0] << 8)) >> 8) / 8388608f,
                (false, 32) => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
                _ => throw new NotSupportedException($"対応していない形式です（{format.Encoding}, {format.BitsPerSample}bit）。"),
            };
        }

        return count;
    }

    private static bool IsExtensibleFloat(WaveFormat format) =>
        format is WaveFormatExtensible ext && ext.SubFormat == IeeeFloatSubFormat;
}
