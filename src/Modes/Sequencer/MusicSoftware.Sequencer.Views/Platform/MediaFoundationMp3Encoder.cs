using MusicSoftware.Sequencer.Export;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Views.Platform;

/// <summary>Windows の Media Foundation で 16bit の WAV を MP3 に変換する。</summary>
internal sealed class MediaFoundationMp3Encoder : IMp3Encoder
{
    private bool? _available;

    public bool IsAvailable => _available ??= CheckAvailable();

    public void Encode(string wavPath, string mp3Path, int bitrateKbps)
    {
        MediaFoundationApi.Startup();
        using var reader = new WaveFileReader(wavPath);
        MediaFoundationEncoder.EncodeToMp3(reader, mp3Path, bitrateKbps * 1000);
    }

    private static bool CheckAvailable()
    {
        try
        {
            MediaFoundationApi.Startup();
            return MediaFoundationEncoder.SelectMediaType(AudioSubtypes.MFAudioFormat_MP3, new WaveFormat(48000, 2), 192000) is not null;
        }
        catch (Exception)
        {
            // Media Foundation がない Windows（N エディションなど）では使えない
            return false;
        }
    }
}
