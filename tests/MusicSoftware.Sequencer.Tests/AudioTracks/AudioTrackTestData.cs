using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests.AudioTracks;

/// <summary>音声トラックのテスト用の WAV を作る。</summary>
internal static class AudioTrackTestData
{
    /// <summary>
    /// float の WAV を書く。値は value（左）と -value（右）の一定値（モノラルなら value だけ）。
    /// </summary>
    public static string WriteWav(string path, double seconds, int sampleRate = 48000, int channels = 2, float value = 0.5f)
    {
        int frames = (int)Math.Round(seconds * sampleRate);
        var samples = new float[frames * channels];
        for (int f = 0; f < frames; f++)
        {
            samples[f * channels] = value;
            if (channels == 2)
            {
                samples[(f * channels) + 1] = -value;
            }
        }

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using (var writer = new WaveFileWriter(stream, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels)))
        {
            writer.WriteSamples(samples, 0, samples.Length);
        }

        return path;
    }

    /// <summary>決まった並びを繰り返し返す（または止まる）偽の音源。</summary>
    public sealed class FakeProvider : ISampleProvider
    {
        private readonly Queue<int> _reads;
        private readonly bool _endless;

        /// <summary>作成する。</summary>
        /// <param name="sampleRate">周波数</param>
        /// <param name="channels">チャンネル数</param>
        /// <param name="reads">1回ごとに返すサンプル数（尽きたら endless なら満杯、そうでなければ 0）</param>
        /// <param name="endless">いつまでも返すか</param>
        public FakeProvider(int sampleRate, int channels, IEnumerable<int> reads, bool endless = false)
        {
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
            _reads = new Queue<int>(reads);
            _endless = endless;
        }

        public WaveFormat WaveFormat { get; }

        public int Read(Span<float> buffer)
        {
            int count = _reads.Count > 0 ? Math.Min(_reads.Dequeue(), buffer.Length) : (_endless ? buffer.Length : 0);
            buffer[..count].Fill(0.25f);
            return count;
        }
    }
}
