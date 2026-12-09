using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Model;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.IO;

/// <summary>
/// SequencePlayer をリアルタイムより速く回して WAV に書き出す（48kHz・ステレオ・16bit/24bit）。
/// 長さは最後のノートの終わり＋2秒（余韻）。中断と進捗に対応する。
/// </summary>
public static class WavExporter
{
    /// <summary>サンプリング周波数</summary>
    public const int SampleRate = 48000;

    /// <summary>最後のノートの後に足す余韻（秒）</summary>
    public const double TailSeconds = 2;

    private const int BlockFrames = 4096;

    /// <summary>書き出すフレーム数を求める。</summary>
    public static long CalculateFrames(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var clock = new TransportClock(SampleRate);
        clock.Apply(project);
        return clock.TicksToSamples(project.EndTick) + (long)(TailSeconds * SampleRate);
    }

    /// <summary>ストリームへ書き出す。ストリームは閉じない。</summary>
    /// <param name="project">プロジェクト</param>
    /// <param name="factory">楽器を作る（トラックごとに新しく作り、終わったら破棄する）</param>
    /// <param name="output">書き出し先</param>
    /// <param name="bitsPerSample">16 または 24</param>
    /// <param name="progress">進捗（0～1）</param>
    /// <param name="token">中断</param>
    /// <returns>書き出したフレーム数</returns>
    public static long Export(SequencerProject project, ISynthesizerFactory factory, Stream output, int bitsPerSample, IProgress<double>? progress, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(output);
        if (bitsPerSample is not (16 or 24))
        {
            throw new ArgumentOutOfRangeException(nameof(bitsPerSample), "16 か 24 を指定してください。");
        }

        var synths = new List<ISynthesizer>();
        try
        {
            foreach (SequencerTrack track in project.Tracks)
            {
                synths.Add(SequencerInstrumentFactory.CreateFor(factory, track));
            }

            var clock = new TransportClock(SampleRate);
            clock.Apply(project);
            using var player = new SequencePlayer(clock, vst3Host: SequencerInstrumentFactory.HostOf(factory)) { StopAtEnd = false };
            player.SetSnapshot(PlaybackSnapshot.Build(project, synths, ignoreLoop: true));
            player.Start(0);

            long total = CalculateFrames(project);
            int bytesPerSample = bitsPerSample / 8;
            var floats = new float[BlockFrames * 2];
            var bytes = new byte[BlockFrames * 2 * bytesPerSample];
            using var writer = new WaveFileWriter(output, new WaveFormat(SampleRate, bitsPerSample, 2));
            long written = 0;
            int lastPercent = -1;
            while (written < total)
            {
                token.ThrowIfCancellationRequested();
                int frames = (int)Math.Min(BlockFrames, total - written);
                Span<float> block = floats.AsSpan(0, frames * 2);
                player.Read(block);
                int count = Encode(block, bytes, bitsPerSample);
                writer.Write(bytes, 0, count);
                written += frames;

                int percent = (int)(written * 100 / total);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress?.Report(percent / 100.0);
                }
            }

            return written;
        }
        finally
        {
            foreach (ISynthesizer synth in synths)
            {
                synth.Dispose();
            }
        }
    }

    /// <summary>ファイルへ書き出す。失敗・中断したときは書きかけのファイルを残さない。</summary>
    public static long ExportToFile(SequencerProject project, ISynthesizerFactory factory, string path, int bitsPerSample, IProgress<double>? progress, CancellationToken token)
    {
        string temp = path + ".tmp";
        try
        {
            long frames;
            using (FileStream stream = File.Create(temp))
            {
                frames = Export(project, factory, stream, bitsPerSample, progress, token);
            }

            File.Move(temp, path, overwrite: true);
            return frames;
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    /// <summary>float（-1～1）を整数の PCM（リトルエンディアン）に変換する。</summary>
    /// <returns>書いたバイト数</returns>
    internal static int Encode(ReadOnlySpan<float> samples, byte[] bytes, int bitsPerSample)
    {
        int pos = 0;
        foreach (float sample in samples)
        {
            float s = Math.Clamp(sample, -1f, 1f);
            if (bitsPerSample == 16)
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
}
