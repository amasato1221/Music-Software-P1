using NAudio.Wave;

namespace MusicSoftware.Recorder.Recording;

/// <summary>録音ファイルの形式（WAV、16bit/24bit、44.1kHz/48kHz、モノラル/ステレオ）。</summary>
/// <param name="SampleRate">サンプリング周波数</param>
/// <param name="BitDepth">量子化ビット数</param>
/// <param name="Channels">チャンネル数</param>
public sealed record RecordingFormat(int SampleRate, int BitDepth, int Channels)
{
    /// <summary>選べるサンプリング周波数</summary>
    public static IReadOnlyList<int> SampleRates { get; } = new[] { 44100, 48000 };

    /// <summary>選べるビット数</summary>
    public static IReadOnlyList<int> BitDepths { get; } = new[] { 16, 24 };

    /// <summary>選べるチャンネル数</summary>
    public static IReadOnlyList<int> ChannelCounts { get; } = new[] { 1, 2 };

    /// <summary>既定値（48kHz / 16bit / ステレオ）</summary>
    public static RecordingFormat Default { get; } = new(48000, 16, 2);

    /// <summary>選べる値の組み合わせかどうか。</summary>
    public bool IsSupported =>
        SampleRates.Contains(SampleRate) && BitDepths.Contains(BitDepth) && ChannelCounts.Contains(Channels);

    /// <summary>1 秒の録音で増えるファイルのバイト数（空き容量の見積もりに使う）</summary>
    public long BytesPerSecond => (long)SampleRate * Channels * Math.Max(1, BitDepth / 8);

    /// <summary>WAV ファイルの形式（PCM）</summary>
    public WaveFormat ToFileFormat() => new(SampleRate, BitDepth, Channels);

    /// <summary>入力デバイスに頼む形式（float）</summary>
    public WaveFormat ToInputFormat() => WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, Channels);
}

/// <summary>録音の状態</summary>
public enum RecordingState
{
    /// <summary>停止中</summary>
    Stopped,

    /// <summary>録音中</summary>
    Recording,

    /// <summary>一時停止中</summary>
    Paused,
}
