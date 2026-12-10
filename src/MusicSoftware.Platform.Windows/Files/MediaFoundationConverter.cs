using MusicSoftware.Core.PhoneImport;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Files;

/// <summary>Windows の Media Foundation で m4a・aac を WAV に変換する。</summary>
public sealed class MediaFoundationConverter : IAudioFileConverter
{
    /// <inheritdoc />
    public void ConvertToWav(string source, string destination)
    {
        using var reader = new MediaFoundationReader(source);
        // パスを渡す版はファイルを確実に閉じる（Stream 版は閉じないため使わない）
        WaveFileWriter.CreateWaveFile(destination, reader);
    }
}
