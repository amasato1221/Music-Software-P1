using MusicSoftware.Audio.Dsp;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>
/// 3チャンネル以上の音から左右だけを取り出す部品（もとは PlaybackEngine の中。パート分離と共用するため外へ出した）のテスト。
/// 判定は「作業用の配列が足りないか」（B1）と「読めたフレームの繰り返し」（B2）の2つで、どちらも単一条件。
/// B1 真・偽、B2 0回・1回以上をすべて通す（命令・判定条件・条件・複数条件網羅。複合条件はない）。
/// </summary>
public class FirstTwoChannelsSampleProviderTests
{
    /// <summary>決まった配列を返す音。chunk を指定すると1回にその数までしか返さない。</summary>
    private sealed class ArraySource(float[] samples, int sampleRate, int channels, int chunk = int.MaxValue) : ISampleProvider
    {
        private int _position;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);

        /// <summary>最後に頼まれた数</summary>
        public int LastRequested { get; private set; }

        public int Read(Span<float> buffer)
        {
            LastRequested = buffer.Length;
            int n = Math.Min(Math.Min(buffer.Length, chunk), samples.Length - _position);
            samples.AsSpan(_position, n).CopyTo(buffer);
            _position += n;
            return n;
        }
    }

    [Fact]
    public void 作成_null_例外() =>
        Assert.Throws<ArgumentNullException>(() => new FirstTwoChannelsSampleProvider(null!));

    [Fact]
    public void 形式_同じ周波数の浮動小数点ステレオ()
    {
        var provider = new FirstTwoChannelsSampleProvider(new ArraySource(Array.Empty<float>(), 44100, 6));

        Assert.Equal(44100, provider.WaveFormat.SampleRate);
        Assert.Equal(2, provider.WaveFormat.Channels);
        Assert.Equal(WaveFormatEncoding.IeeeFloat, provider.WaveFormat.Encoding);
    }

    [Fact]
    public void 読む_最初の2チャンネルだけを並べる_B1真_B2が1回以上()
    {
        // 3ch: (L, R, C) × 3 フレーム
        float[] data = { 1, 2, 9, 3, 4, 9, 5, 6, 9 };
        var source = new ArraySource(data, 48000, 3);
        var provider = new FirstTwoChannelsSampleProvider(source);
        var buffer = new float[6];

        int read = provider.Read(buffer);

        Assert.Equal(6, read);
        Assert.Equal(new float[] { 1, 2, 3, 4, 5, 6 }, buffer);
        Assert.Equal(9, source.LastRequested); // 3フレーム × 3ch を元から読む
    }

    [Fact]
    public void 読む_2回目に小さい要求なら配列を作り直さずに読める_B1偽()
    {
        float[] data = { 1, 2, 0, 0, 3, 4, 0, 0, 5, 6, 0, 0 };
        var provider = new FirstTwoChannelsSampleProvider(new ArraySource(data, 48000, 4));

        var first = new float[4];
        Assert.Equal(4, provider.Read(first));
        Assert.Equal(new float[] { 1, 2, 3, 4 }, first);

        // 2回目は 1 フレーム分（作業用の配列は1回目のものが足りる）
        var second = new float[2];
        Assert.Equal(2, provider.Read(second));
        Assert.Equal(new float[] { 5, 6 }, second);
    }

    [Fact]
    public void 読む_元が終わっていれば0_B2が0回()
    {
        var provider = new FirstTwoChannelsSampleProvider(new ArraySource(Array.Empty<float>(), 48000, 3));
        var buffer = new float[] { 7, 7 };

        Assert.Equal(0, provider.Read(buffer));
        Assert.Equal(new float[] { 7, 7 }, buffer); // 書き換えない
    }

    [Fact]
    public void 読む_途中までしか読めないときは読めたフレーム分だけ返す()
    {
        // 1回に 7 サンプルまで（3ch で 2 フレーム＋端数 1）→ 端数は捨てて 2 フレーム
        float[] data = { 1, 2, 0, 3, 4, 0, 5, 6, 0 };
        var provider = new FirstTwoChannelsSampleProvider(new ArraySource(data, 48000, 3, chunk: 7));
        var buffer = new float[6];

        Assert.Equal(4, provider.Read(buffer));
        Assert.Equal(new float[] { 1, 2, 3, 4, 0, 0 }, buffer);
    }

    [Fact]
    public void 読む_要求が奇数なら切り捨てたフレーム数で読む()
    {
        float[] data = { 1, 2, 0, 3, 4, 0 };
        var source = new ArraySource(data, 48000, 3);
        var provider = new FirstTwoChannelsSampleProvider(source);
        var buffer = new float[3];

        Assert.Equal(2, provider.Read(buffer));
        Assert.Equal(3, source.LastRequested); // 1 フレーム × 3ch
        Assert.Equal(new float[] { 1, 2, 0 }, buffer);
    }
}
