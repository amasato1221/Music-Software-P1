using MusicSoftware.Audio.Platform;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Files;

/// <summary>Windows の Media Foundation で WAV を MP3 に変換する。</summary>
public sealed class MediaFoundationMp3FileEncoder : IMp3FileEncoder
{
    private bool? _available;

    /// <inheritdoc />
    public bool IsAvailable => _available ??= CheckAvailable();

    /// <inheritdoc />
    public void Encode(string wavPath, string mp3Path, int bitrateKbps)
    {
        MediaFoundationApi.Startup();
        if (BasicAudioFileReaders.IsWave(wavPath))
        {
            using var wave = new WaveFileReader(wavPath);
            if (IsPcm16(wave.WaveFormat))
            {
                // 16bit PCM の WAV はそのまま渡す（シーケンサーの書き出し）
                MediaFoundationEncoder.EncodeToMp3(wave, mp3Path, bitrateKbps * 1000);
                return;
            }
        }

        // 24bit・32bit float などは 16bit に変えてから渡す（録音ファイル）
        using var reader = new AudioFileReader(wavPath);
        IWaveProvider pcm16 = reader.ToWaveProvider16();
        MediaFoundationEncoder.EncodeToMp3(pcm16, mp3Path, bitrateKbps * 1000);
    }

    /// <summary>16bit PCM か（Media Foundation の MP3 変換はこの形式だけを受け付ける）</summary>
    /// <param name="format">形式</param>
    public static bool IsPcm16(WaveFormat format) =>
        format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16;

    private static bool CheckAvailable()
    {
        try
        {
            MediaFoundationApi.Startup();
            return MediaFoundationEncoder.SelectMediaType(AudioSubtypes.MFAudioFormat_MP3, new WaveFormat(44100, 2), 192000) is not null;
        }
        catch (Exception)
        {
            // Media Foundation がない Windows（N エディションなど）では使えない
            return false;
        }
    }
}
