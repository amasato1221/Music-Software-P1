using MusicSoftware.Audio.Abstractions;

namespace MusicSoftware.Audio.Platform;

/// <summary>
/// ASIO の入力チャンネルの選び方と、チャンネルごとの音とインターリーブ（L,R,L,R…）の並べ替え。
/// ASIO を開く部分（Windows のみ）から OS に依存しない計算だけを取り出したもの。
/// </summary>
public static class AsioRouting
{
    /// <summary>入力の選択肢の ID の頭（WASAPI のデバイス ID と区別する）</summary>
    public const string InputIdPrefix = "asio-in:";

    /// <summary>
    /// 録音の入力の選択肢を作る。1 チャンネルずつ（モノラル）と、隣り合う 2 チャンネル（1+2、3+4…のステレオ）。
    /// 先頭の選択肢（ステレオがあればそれ、なければモノラルの 1）を既定にする。
    /// </summary>
    /// <param name="channelNames">ドライバーが返す入力チャンネルの名前（空の名前は番号だけ表示）</param>
    public static IReadOnlyList<AudioDeviceInfo> InputChoices(IReadOnlyList<string> channelNames)
    {
        ArgumentNullException.ThrowIfNull(channelNames);
        var choices = new List<AudioDeviceInfo>();
        for (int i = 0; i + 1 < channelNames.Count; i += 2)
        {
            choices.Add(new AudioDeviceInfo($"{InputIdPrefix}{i}+{i + 1}", $"ASIO 入力 {i + 1}+{i + 2}（ステレオ）", false));
        }

        for (int i = 0; i < channelNames.Count; i++)
        {
            string name = string.IsNullOrWhiteSpace(channelNames[i]) ? string.Empty : $"：{channelNames[i].Trim()}";
            choices.Add(new AudioDeviceInfo($"{InputIdPrefix}{i}", $"ASIO 入力 {i + 1}{name}", false));
        }

        if (choices.Count > 0)
        {
            choices[0] = choices[0] with { IsDefault = true };
        }

        return choices;
    }

    /// <summary>
    /// 入力の ID から使うチャンネルを読む。読めない・範囲外なら既定（ステレオ 1+2、1 チャンネルしかなければ 1）。
    /// </summary>
    /// <param name="id">入力の ID（WASAPI の ID や null のこともある）</param>
    /// <param name="channelCount">ドライバーの入力チャンネル数（1 以上）</param>
    /// <returns>最初のチャンネル（0 から）と、チャンネル数（1 か 2）</returns>
    public static (int First, int Count) ParseInput(string? id, int channelCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(channelCount, 1);
        (int First, int Count) fallback = (0, Math.Min(2, channelCount));
        if (id is null || !id.StartsWith(InputIdPrefix, StringComparison.Ordinal))
        {
            return fallback;
        }

        string[] parts = id[InputIdPrefix.Length..].Split('+');
        if (parts.Length > 2 || !int.TryParse(parts[0], out int first))
        {
            return fallback;
        }

        int count = parts.Length;
        bool pairOk = count == 1 || (int.TryParse(parts[1], out int second) && second == first + 1);
        if (!pairOk || first < 0 || first + count > channelCount)
        {
            return fallback;
        }

        return (first, count);
    }

    /// <summary>インターリーブの音（L,R,L,R…）を左右のチャンネルに分ける。</summary>
    /// <param name="interleaved">ステレオの音（frames × 2）</param>
    /// <param name="left">左（frames）</param>
    /// <param name="right">右（frames）</param>
    public static void Deinterleave(ReadOnlySpan<float> interleaved, Span<float> left, Span<float> right)
    {
        int frames = Math.Min(left.Length, right.Length);
        if (interleaved.Length < frames * 2)
        {
            throw new ArgumentException("ステレオの音が足りません。", nameof(interleaved));
        }

        for (int i = 0; i < frames; i++)
        {
            left[i] = interleaved[i * 2];
            right[i] = interleaved[(i * 2) + 1];
        }
    }

    /// <summary>1 チャンネル、または 2 チャンネルの音をインターリーブに並べる。</summary>
    /// <param name="first">1 チャンネル目</param>
    /// <param name="second">2 チャンネル目（モノラルなら空）</param>
    /// <param name="destination">書き込み先（モノラルは frames、ステレオは frames × 2）</param>
    /// <returns>書いたサンプル数</returns>
    public static int Interleave(ReadOnlySpan<float> first, ReadOnlySpan<float> second, Span<float> destination)
    {
        if (second.IsEmpty)
        {
            first.CopyTo(destination);
            return first.Length;
        }

        int frames = Math.Min(first.Length, second.Length);
        if (destination.Length < frames * 2)
        {
            throw new ArgumentException("書き込み先が足りません。", nameof(destination));
        }

        for (int i = 0; i < frames; i++)
        {
            destination[i * 2] = first[i];
            destination[(i * 2) + 1] = second[i];
        }

        return frames * 2;
    }

    /// <summary>フレーム数をミリ秒にする（サンプリング周波数が 0 以下なら 0）。</summary>
    public static double FramesToMs(int frames, int sampleRate) =>
        sampleRate <= 0 ? 0 : Math.Max(0, frames) * 1000.0 / sampleRate;
}
