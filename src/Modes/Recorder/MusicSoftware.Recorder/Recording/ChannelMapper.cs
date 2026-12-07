namespace MusicSoftware.Recorder.Recording;

/// <summary>チャンネル数の変換（モノラル⇔ステレオなど）。</summary>
public static class ChannelMapper
{
    /// <summary>
    /// インターリーブされたサンプル列のチャンネル数を変える。
    /// 出力が1チャンネルなら全チャンネルの平均、それ以外は入力のチャンネルを順に割り当てる（足りない分は繰り返す）。
    /// </summary>
    /// <returns>書き込んだサンプル数</returns>
    public static int Map(ReadOnlySpan<float> source, int sourceChannels, Span<float> destination, int destinationChannels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sourceChannels, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(destinationChannels, 0);
        int frames = source.Length / sourceChannels;
        if (destination.Length < frames * destinationChannels)
        {
            throw new ArgumentException("書き込み先が小さすぎます。", nameof(destination));
        }

        if (sourceChannels == destinationChannels)
        {
            source[..(frames * sourceChannels)].CopyTo(destination);
            return frames * sourceChannels;
        }

        for (int f = 0; f < frames; f++)
        {
            ReadOnlySpan<float> frame = source.Slice(f * sourceChannels, sourceChannels);
            if (destinationChannels == 1)
            {
                float sum = 0;
                foreach (float v in frame)
                {
                    sum += v;
                }

                destination[f] = sum / sourceChannels;
            }
            else
            {
                for (int ch = 0; ch < destinationChannels; ch++)
                {
                    destination[f * destinationChannels + ch] = frame[ch % sourceChannels];
                }
            }
        }

        return frames * destinationChannels;
    }
}
