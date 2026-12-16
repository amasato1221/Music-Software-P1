using NAudio.Dsp;
using NAudio.Wave;

namespace MusicSoftware.Audio.Dsp;

/// <summary>
/// 高音質のサンプリング周波数変換（Issue #129）。
/// NAudio の WdlResamplingSampleProvider は初期設定のままだと IIR の低域通過フィルターがかかり、
/// 44.1kHz↔48kHz で 12kHz が約 -3dB、16kHz が約 -11dB と高音が削られて音がこもる。
/// ここでは同じ WDL の変換器を窓付き sinc（128 タップ）で使い、20kHz まで平らにする。
/// 元の音が終わったら、変換器の中に残った最後の部分を 0 を送って出し切り、
/// 出力の長さを「元の長さ × 変換後の周波数 ÷ 元の周波数」（切り上げ）にそろえる。
/// </summary>
public sealed class HighQualityResampler : ISampleProvider
{
    /// <summary>sinc のタップ数（多いほど折り返しが減る。128 で折り返し -100dB 以下）</summary>
    public const int SincSize = 128;

    /// <summary>sinc の補間の細かさ</summary>
    public const int SincInterpolationSize = 32;

    private readonly ISampleProvider _source;
    private readonly WdlResampler _resampler = new();
    private readonly int _channels;
    private readonly int _sourceRate;
    private readonly int _targetRate;
    private long _framesIn;
    private long _framesOut;
    private bool _sourceEnded;

    /// <summary>作成する。</summary>
    /// <param name="source">元の音（IEEE float）</param>
    /// <param name="sampleRate">変換後のサンプリング周波数</param>
    public HighQualityResampler(ISampleProvider source, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        if (source.WaveFormat.Encoding != WaveFormatEncoding.IeeeFloat)
        {
            throw new ArgumentException("浮動小数点（IEEE float）の音だけ変換できます。", nameof(source));
        }

        _source = source;
        _channels = source.WaveFormat.Channels;
        _sourceRate = source.WaveFormat.SampleRate;
        _targetRate = sampleRate;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, _channels);
        _resampler.SetMode(true, 0, true, SincSize, SincInterpolationSize);
        _resampler.SetFeedMode(false);
        _resampler.SetRates(_sourceRate, sampleRate);
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int framesRequested = buffer.Length / _channels;
        if (_sourceEnded)
        {
            // 元の音が終わった後は、元の長さに見合う分だけ出し切る
            framesRequested = (int)Math.Min(framesRequested, Math.Max(0, ExpectedFramesOut() - _framesOut));
        }

        if (framesRequested == 0)
        {
            return 0;
        }

        int inNeeded = _resampler.ResamplePrepare(framesRequested, _channels, out Span<float> inBuffer);
        Span<float> input = inBuffer[..(inNeeded * _channels)];
        int inRead = 0;
        if (!_sourceEnded)
        {
            inRead = ReadFully(input) / _channels;
            _framesIn += inRead;
            _sourceEnded = inRead < inNeeded;
        }

        // 足りない分は 0（変換器の中に残った最後の部分を押し出す）
        input[(inRead * _channels)..].Clear();
        int framesOut = _resampler.ResampleOut(buffer, inNeeded, framesRequested, _channels);
        if (_sourceEnded)
        {
            framesOut = (int)Math.Min(framesOut, Math.Max(0, ExpectedFramesOut() - _framesOut));
        }

        _framesOut += framesOut;
        return framesOut * _channels;
    }

    /// <summary>元の音を読んだ長さから決まる、出力の全体の長さ（フレーム）。</summary>
    private long ExpectedFramesOut() => (long)Math.Ceiling(_framesIn * (double)_targetRate / _sourceRate);

    /// <summary>元の音が途中で少なく返しても、終わりまでは続けて読む。戻り値は読んだサンプル数。</summary>
    private int ReadFully(Span<float> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = _source.Read(buffer[total..]);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
